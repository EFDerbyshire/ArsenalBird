using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ArsenalBirdTest;

// Flies a drone where the game's own pilot can't: away from its cell and back up into it. Runs on the host only, like every AI pilot.
internal abstract class LedPilot : PilotBaseState
{
	protected Drone drone;
	protected Carrier carrier;

	protected LedPilot(Drone drone) => (this.drone, carrier) = (drone, drone.Carrier);

	public override void EnterState(Pilot pilot)
	{
		this.pilot = pilot;
		Initialize(pilot);
		pilot.flightInfo.HasTakenOff = true;
		if (aircraft.gearState == LandingGear.GearState.LockedExtended) aircraft.SetGear(deployed: false);
		aircraft.SetFlightAssist(enabled: true);
	}

	public override void LeaveState() => Carrier.Led.Remove(aircraft);

	public override void UpdateState(Pilot pilot) { }

	protected bool NoShip => carrier == null || carrier.ship == null || carrier.ship.disabled;

	protected void OnItsOwn() => pilot.SwitchState(pilot.AICombatState);

	protected void Turn(Quaternion to, float quick, float most)
	{
		var rb = aircraft.rb;
		(to * Quaternion.Inverse(rb.rotation)).ToAngleAxis(out var angle, out var axis);
		if (angle > 180f) angle -= 360f;
		rb.angularVelocity = Mathf.Abs(angle) < 0.01f || float.IsInfinity(axis.x) ? Vector3.zero : Vector3.ClampMagnitude(axis * (angle * Mathf.Deg2Rad * quick), most);
	}

	/// <summary>What it adds to its velocity to keep clear of the other drones. led: see Paths.Push.</summary>
	protected Vector3 Others(Vector3 here, bool led = false) => Others(drone, here, led);

	internal static Vector3 Others(Drone drone, Vector3 here, bool led = false)
	{
		var push = Vector3.zero;
		foreach (var other in drone.Carrier.Flying)
			if (other != drone && other.Craft != null) push += Paths.Push(here - other.Craft.rb.position, drone.Craft.rb.linearVelocity - other.Craft.rb.linearVelocity, led);
		return push;
	}

	protected void Fly(Vector3 velocity)
	{
		controlInputs.throttle = Mathf.Clamp01(0.6f + (velocity.magnitude - aircraft.speed) * 0.05f);
		controlInputs.customAxis1 = 1f;
		aircraft.autopilot.AutoAim((aircraft.transform.position + velocity * 6f).ToGlobalPosition(), aimVelocity: true, ignoreCollisions: false, runwayAlign: false, 0.9f, 75f, followTerrain: false, 0f, Vector3.zero);
	}
}

// In a fight the game's own pilot has the drone, and that knows nothing of the others: many that go for the same target would run into each other, or into each other's fire.
[HarmonyPatch]
internal static class FightPatches
{
	private const float Looks = 0.1f; // s between two looks round

	[HarmonyPatch(typeof(AutopilotPlane), nameof(AutopilotPlane.AutoAim))]
	[HarmonyPrefix]
	private static void KeepsApart(AutopilotPlane __instance, ref GlobalPosition toDestination, ref bool aimVelocity)
	{
		var craft = __instance.aircraft;
		if (Carrier.Of(craft) is not { } drone || craft.pilots[0].currentState is not AIPilotCombatModes) return;
		if (Time.timeSinceLevelLoad >= drone.Looked + Looks) (drone.Looked, drone.Push) = (Time.timeSinceLevelLoad, LedPilot.Others(drone, craft.rb.position));
		if (drone.Push.sqrMagnitude < 1f) return;
		var way = (toDestination - craft.GlobalPosition()).normalized * Mathf.Max(craft.speed, 100f) + drone.Push * Paths.Fights;
		(toDestination, aimVelocity) = (craft.GlobalPosition() + way.normalized * 3000f, true);
	}

	// shortcut: only her own drones, add other friendly aircraft if they get hit too
	[HarmonyPatch(typeof(Pilot), nameof(Pilot.Fire))]
	[HarmonyPrefix]
	private static bool HoldsFire(Pilot __instance)
	{
		var craft = __instance.aircraft;
		if (Carrier.Of(craft) is not { } drone || craft.weaponManager.currentWeaponStation is not { WeaponInfo: { gun: true } gun, Weapons: { Count: > 0 } guns } || guns[0] == null) return true;
		Vector3 from = guns[0].transform.position, aim = guns[0].transform.forward;
		foreach (var other in drone.Carrier.Flying)
			if (other != drone && other.Craft != null && Paths.InTheWay(other.Craft.rb.position - from, other.Craft.rb.linearVelocity - craft.rb.linearVelocity, aim, gun.muzzleVelocity, gun.targetRequirements.maxRange * 1.5f)) return false;
		return true;
	}
}

// It has dropped upside down (Bays.cs showed that): it falls clear of the wing, rolls upright and draws ahead, then its own pilot has it.
internal sealed class Launching : LedPilot
{
	private float age = Paths.Shown;
	private bool port;
	private Vector3 ship, ahead, up = Vector3.up;

	public Launching(Drone drone) : base(drone) { }

	public override void EnterState(Pilot pilot)
	{
		base.EnterState(pilot);
		stateDisplayName = "Leaving the ship";
		controlInputs.throttle = 1f;
		ahead = aircraft.transform.forward;
		port = !NoShip && carrier.transform.InverseTransformPoint(aircraft.transform.position).x < 0f;
		ship = NoShip ? aircraft.rb.linearVelocity : carrier.Moves(aircraft.rb.position);
	}

	public override void FixedUpdateState(Pilot pilot)
	{
		if (aircraft == null || aircraft.disabled) return;
		age += Time.fixedDeltaTime;
		controlInputs.throttle = 1f;
		if (age >= Paths.Leaves)
		{
			Carrier.Led.Remove(aircraft);
			OnItsOwn(); // Carrier.cs sends it home if it was called back
			return;
		}
		// It goes along with her turns and her bank meanwhile: those that left before and after it would cross its way otherwise.
		if (!NoShip) (ahead, up, ship) = (carrier.transform.forward, carrier.transform.up, carrier.Moves(aircraft.rb.position));
		var goes = Paths.Drop(age);
		var fan = Paths.Fan(drone.Number - 1, port, age);
		var velocity = ship + up * (goes.y + fan.y) + ahead * (goes.z + fan.z) + Vector3.Cross(up, ahead) * fan.x;
		aircraft.rb.linearVelocity = velocity;
		// Its nose follows its way slowly: at first it lies as it was let go.
		var nose = Vector3.Slerp(ahead, velocity.normalized, Mathf.InverseLerp(Paths.Shown, Paths.Free, age));
		Turn(Quaternion.LookRotation(nose, up) * Quaternion.Euler(0f, 0f, Paths.Over(age)), 8f, 5f);
	}
}

// Back home: round to a place behind and below her, from there led in under its cell, where it rolls over, and close up to it. Then the cell has it (Bays.cs).
internal sealed class Returning : LedPilot
{
	private readonly Bay bay;
	private bool last, lane; // led by her; in line with its cell
	private float held;
	private Vector3 speed; // as seen from the ship

	public Returning(Drone drone, Bay bay) : base(drone) => this.bay = bay;

	public override void EnterState(Pilot pilot)
	{
		base.EnterState(pilot);
		stateDisplayName = "Returning to the ship";
		bay.Incoming = this;
	}

	public override void LeaveState()
	{
		base.LeaveState();
		if (bay.Incoming == this) bay.Incoming = null;
	}

	public bool MayTurnBack => !last;

	public bool Gone => aircraft == null || aircraft.disabled;

	public override void FixedUpdateState(Pilot pilot)
	{
		if (Gone) return;
		if (NoShip || !carrier.Works(bay)) { OnItsOwn(); return; } // Carrier.cs finds it another one
		var ship = carrier.transform;
		var hold = bay.Hold;
		if (last) Last(ship, hold, Time.fixedDeltaTime);
		else Join(ship, hold);
	}

	private void Join(Transform ship, Vector3 hold)
	{
		// Her heading only: far behind her, a little pitch or bank would swing the place about.
		var level = Quaternion.Euler(0f, ship.eulerAngles.y, 0f);
		var here = aircraft.rb.position;
		var off = Quaternion.Inverse(level) * (here - ship.position) - hold;
		var hers = Quaternion.Inverse(level) * carrier.Moves(ship.position + level * (hold + Paths.Station(bay.Row)));
		var rel = Quaternion.Inverse(level) * aircraft.rb.linearVelocity - hers;
		if ((Paths.Station(bay.Row) - off).magnitude < Paths.Close && rel.magnitude < Paths.Slow && carrier.MayLineUp(bay)) Begin(ship);
		else
		{
			var way = Paths.Join(off, hold.x, bay.Row, hers);
			var real = Quaternion.Inverse(ship.rotation);
			way.y = Paths.Clear(real * (here - ship.position), real * (aircraft.rb.linearVelocity - carrier.Moves(here)), way.y - hers.y) + hers.y;
			Fly(level * way + Others(here));
		}
	}

	private void Begin(Transform ship)
	{
		last = true;
		Carrier.Led.Add(aircraft);
		if (!aircraft.simplePhysics) aircraft.SetSimplePhysics();
		carrier.Apart(aircraft);
		speed = Quaternion.Inverse(ship.rotation) * (aircraft.rb.linearVelocity - carrier.Moves(aircraft.rb.position));
	}

	private void Last(Transform ship, Vector3 hold, float dt)
	{
		var here = aircraft.rb.position;
		var off = Quaternion.Inverse(ship.rotation) * (here - ship.position) - hold;
		if (off.z > -130f) bay.Expect();
		var before = speed;
		speed = Paths.Step(off, speed, bay.Row, !bay.Busy, ref lane, carrier.Calm, dt);
		if (!lane) speed += Vector3.ClampMagnitude(Quaternion.Inverse(ship.rotation) * Others(here, true), 20f) * dt;
		aircraft.rb.linearVelocity = carrier.Moves(here) + ship.rotation * speed;
		controlInputs.throttle = 0.6f;
		// Far off it banks and points as it flies; close by it lies in the air as she does, and turns on its back.
		var near = Mathf.InverseLerp(120f, 20f, off.magnitude);
		var pull = ship.rotation * ((speed - before) / dt);
		var free = Quaternion.LookRotation(aircraft.rb.linearVelocity, Vector3.up * 9.81f + Vector3.ProjectOnPlane(pull, aircraft.rb.linearVelocity.normalized));
		Turn(Quaternion.Slerp(free, ship.rotation, near) * Quaternion.Euler(0f, 0f, Paths.Turned(off.z)), near >= 1f ? 12f : 3f, near >= 1f ? 7f : 1.5f);
		held = off.magnitude < Paths.Window && !bay.Busy ? held + dt : 0f;
		if (held > 0.25f * (1f - carrier.Calm)) carrier.TakeAboard(drone, bay, off);
	}
}
