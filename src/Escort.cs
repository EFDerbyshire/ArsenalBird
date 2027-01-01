// Escorting a unit: whom, whose place each drone takes beside it, and when its escorts give up. The flight itself: Wedge.cs.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ArsenalBirdTest;

internal sealed partial class Carrier
{
	private const float Landed = 60f, Flock = 15000f; // s an escorted aircraft stands on the ground before they leave it; m within which another drone takes the place of the one they escorted

	private static bool Stays(Drone drone) => drone.Craft != null && !drone.Craft.disabled && !drone.Home && drone.Craft.pilots[0].currentState is not Returning;

	/// <summary>Whether it is any use to send a drone out with this again; for the escort of another drone, whether that goes out again.</summary>
	private bool Goes(Duty duty) => duty.GoesOn() && (duty.Order != Order.Escort || duty.Lead == 0 || LeadGoes(duty.Lead));

	/// <summary>That drone is out, or will be: it comes back out after rearming.</summary>
	private bool LeadGoes(int number) => WillLaunch(number) || At(number, out _) == Berth.Leaving || (Out(number) is { } lead && (Stays(lead) || (Again && Goes(lead.Duty))));

	private int LeadOf(int number)
	{
		var duty = waiting.GetValueOrDefault(number) ?? Out(number)?.Duty;
		return duty == null ? 0 : duty.Order == Order.Escort ? duty.Lead : duty.After?.Lead ?? 0;
	}

	/// <summary>Whether that drone is this one, or escorts it, or escorts one that does.</summary>
	private bool Follows(int number, int whom)
	{
		for (var steps = 0; number > 0 && steps < 100; steps++, number = LeadOf(number))
			if (number == whom) return true;
		return false;
	}

	/// <summary>An escort looks after its unit, once a second. True: there is nothing left to escort, it comes home.</summary>
	private bool Leaves(Drone drone)
	{
		var duty = drone.Duty;
		if (duty.Lead > 0)
		{
			var lead = Out(duty.Lead);
			if (lead == null || !Stays(lead))
			{
				if (drone.With is null && LeadGoes(duty.Lead)) { duty.Guard = null; return false; } // not out yet: round the ship until it is
				// It goes home, or is lost: on to the next of its flight, if there is one.
				var kit = lead?.Kit ?? TubeOf(duty.Lead)?.kit;
				var next = flying.Where(d => d != drone && d.Kit == kit && Stays(d) && d.Duty.Order != Order.Escort && LeadOf(d.Number) == 0 && Duty.Across(d.Craft.GlobalPosition(), drone.Craft.GlobalPosition()) < Flock)
					.OrderBy(d => Duty.Across(d.Craft.GlobalPosition(), drone.Craft.GlobalPosition())).FirstOrDefault();
				if (next == null)
				{
					Say($"Drone {drone.Number}: drone {duty.Lead} {(lead == null ? "is gone" : "is on its way home")}, coming home too");
					return true;
				}
				Say($"Drone {drone.Number}: now escorting drone {next.Number}");
				(duty.Lead, lead) = (next.Number, next);
			}
			duty.Guard = lead.Craft;
		}
		if (duty.Guard is null) return false; // the ship
		if (duty.Charge == null)
		{
			Say($"Drone {drone.Number}: the unit it escorted is gone, coming home");
			return true;
		}
		Join(drone, duty.Guard);
		if (duty.Guard is not Aircraft) return false;
		duty.Flew |= duty.Guard.radarAlt > 30f && duty.Guard.speed > 20f; // (ships of our kind are aircraft too, for the game)
		if (!duty.Flew || !Duty.Stands(duty.Guard)) duty.Down = 0f;
		else if (duty.Down == 0f) duty.Down = Time.timeSinceLevelLoad;
		else if (Time.timeSinceLevelLoad > duty.Down + Landed)
		{
			Say($"Drone {drone.Number}: {duty.Whom} has landed, coming home");
			return true;
		}
		return false;
	}

	/// <summary>The first free place in the wedge, which it then keeps: they would cross each other's way if all moved up.</summary>
	private static void Join(Drone drone, Unit guard)
	{
		if (ReferenceEquals(drone.With, guard)) return;
		var taken = all.SelectMany(h => h.flying).Where(d => d != drone && !d.Home && ReferenceEquals(d.With, guard)).Select(d => d.Slot).ToHashSet();
		(drone.With, drone.Slot) = (guard, 0);
		while (taken.Contains(drone.Slot)) drone.Slot++;
	}
}
