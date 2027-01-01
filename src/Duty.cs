using System.Collections.Generic;
using UnityEngine;

namespace ArsenalBirdTest;

internal enum Order { Free, Hunt, Attack, Escort, Hold, Recall } // Free: nobody told it anything, its own pilot decides

internal sealed class Duty
{
	internal const float Area = 12000f, Held = 10000f; // m: "hunt there" and "hold there" are what is so near to that point
	private const float Harm = 0.1f; // of 1, in the game's own table of who is a danger to whom
	private const float Air = 15000f, Surface = 10000f; // m from the ship, or whatever it escorts: what an escort goes for

	public Order Order;
	public bool There; // hunt round Point, not everywhere
	public GlobalPosition Point;
	public List<Unit> Targets = new();
	public Unit Guard; // whom it escorts; null: the ship itself
	public int Lead; // Guard is this drone of the same ship: a new aircraft each time that one goes out
	public bool Flew; // Guard has been seen flying
	public float Down; // since when Guard, having flown, stands on the ground; 0: it doesn't
	public Duty After; // what it goes back to once its targets are destroyed
	public bool Repeats; // not given again by anyone: it goes on with this after rearming

	public Duty Copy() => new() { Order = Order, There = There, Point = Point, Targets = new List<Unit>(Targets), After = After, Guard = Guard, Lead = Lead };

	public bool Placed => Order == Order.Hold || (Order == Order.Hunt && There);

	/// <summary>The unit it escorts, while that is there; else it keeps to the ship.</summary>
	public Unit Charge => Order == Order.Escort && Guard != null && !Guard.disabled ? Guard : null;

	public string Whom => Lead > 0 ? $"drone {Lead}" : Guard != null ? Guard.unitName : "the ship";

	/// <summary>Standing on the ground, a runway or a deck.</summary>
	public static bool Stands(Unit unit) => unit.radarAlt < 10f && unit.speed < 40f;

	public void Forget() => Targets.RemoveAll(t => t == null || t.disabled);

	/// <summary>Whether it is any use to send a drone out with this again.</summary>
	public bool GoesOn()
	{
		Forget();
		if (Order == Order.Escort && Lead == 0 && Guard is not null) return Charge != null && !(Flew && Stands(Guard)); // for a drone of ours: Escort.cs
		return Order is Order.Hunt or Order.Escort or Order.Hold || (Order == Order.Attack && (Targets.Count > 0 || (After != null && After.GoesOn())));
	}

	public bool Allows(Unit unit, GlobalPosition at, GlobalPosition ship) => Order switch
	{
		Order.Attack => Targets.Contains(unit),
		Order.Escort => unit is not Missile && Across(at, Charge != null ? Charge.GlobalPosition() : ship) < (unit is Aircraft ? Air : Surface) && Harms(unit),
		Order.Hold => unit is not Missile && Across(at, Point) < Held,
		Order.Hunt => !There || Across(at, Point) < Area,
		_ => true
	};

	/// <summary>Round something that flies only what can hurt it; round all else whatever comes near.</summary>
	private bool Harms(Unit unit) => Charge == null || !Flew || Charge.definition.ThreatPosedBy(unit.definition.roleIdentity) > Harm;

	/// <summary>How far apart two places are on the map.</summary>
	public static float Across(GlobalPosition a, GlobalPosition b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
}
