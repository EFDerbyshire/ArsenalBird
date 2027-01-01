using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ArsenalBirdTest;

internal sealed class Drone
{
	public Carrier Carrier;
	public Launcher From;
	public string Kit;
	public int Number;
	public Aircraft Craft;
	public bool Home;
	public float Empty = -1f; // since when it has nothing left to fire
	public Duty Duty = new(); // what its captain told it (Command.cs)
	public Report Heard; // on a guest's machine: what the host says of it (Remote.cs)
	public Report Report => Heard ?? Report.Of(this);
	public Unit With; // whom it has joined as an escort
	public int Slot; // its place in the wedge there (Escort.cs)
	public bool Fresh = true; // a new order: its pilot starts afresh
	public Vector3 Push; // what keeps it clear of the others in a fight, and when it last looked round (Pilots.cs)
	public float Looked;
	public float Looks, Quiet, Lost; // when it looks again for what it may attack; for how long it has found nothing, or not the target it was given
}

// The drones of one ship: out of her open cells, back up into them, and ready again.
// What goes on in a cell is shown by every player's machine for itself. The host alone makes the drones, flies them home and counts them.
internal sealed partial class Carrier : MonoBehaviour
{
	internal const int Each = Ship.Span > 900f ? 20 : 10; // bays in a group
	internal static readonly string[] Launchers = { "Inner starboard", "Inner port", "Mid starboard", "Mid port" }; // also the sections they are in
	internal static readonly HashSet<Aircraft> Led = new();

	public Aircraft ship;
	public Vector3[] openings;  // the middle of each bay's, on the ship

	private Launcher[] launchers;
	private Bay[] bays;
	private readonly List<Drone> flying = new();
	private readonly List<(Drone Drone, float At)> rearming = new();
	private float nextLook, nextDrop;
	private Quaternion was;
	private bool seen;
	private readonly List<(int Number, Vector3 At, float When)> launched = new(); // on the other players' machines: drones that have left a bay but not been numbered yet

	/// <summary>How she turns, rad/s. The host's own figure is nothing for a ship that a guest sails.</summary>
	internal Vector3 Spin { get; private set; }

	/// <summary>1 while she flies steadily, straight or in a gentle turn; 0 while she is thrown about (check/home).</summary>
	internal float Calm { get; private set; }

	private void Awake()
	{
		var parts = GetComponentsInChildren<UnitPart>(true).GroupBy(p => p.name).ToDictionary(g => g.Key, g => g.First());
		launchers = Launchers.Select(l => new Launcher { Name = l }).ToArray();
		bays = openings.Select((o, i) => new Bay(this, i + 1, parts[Launchers[i / Each]], o, launchers[i / Each])).ToArray();
	}

	internal Launcher Fit(DroneTube tube, string place)
	{
		var launcher = launchers[System.Array.IndexOf(Launchers, place)];
		launcher.Tubes[tube.number] = tube;
		return launcher;
	}

	internal void Say(string text)
	{
		if (Radio.Guest(ship)) TellSaid(text);
		else if (GameManager.GetLocalAircraft(out var mine) && mine == ship) SceneSingleton<AircraftActionsReport>.i.ReportText(text, 5f);
	}

	// Measured, because the host doesn't know how a guest's ship turns.
	private void FixedUpdate()
	{
		var now = transform.rotation;
		if (seen) Spin = Vector3.Lerp(Spin, Turning(was, now, Time.fixedDeltaTime), 5f * Time.fixedDeltaTime);
		(was, seen) = (now, true);
		var steady = Level && Spin.sqrMagnitude < 0.06f * 0.06f;
		Calm = Mathf.MoveTowards(Calm, steady ? 1f : 0f, (steady ? 0.5f : 4f) * Time.fixedDeltaTime);
	}

	internal static Vector3 Turning(Quaternion from, Quaternion to, float dt)
	{
		(to * Quaternion.Inverse(from)).ToAngleAxis(out var angle, out var axis);
		if (angle > 180f) angle -= 360f;
		return Mathf.Abs(angle) < 0.0001f || float.IsInfinity(axis.x) ? Vector3.zero : Vector3.ClampMagnitude(axis * (angle * Mathf.Deg2Rad / dt), 0.2f);
	}

	/// <summary>How fast a point that is fixed to her moves.</summary>
	internal Vector3 Moves(Vector3 at) => ship.rb.linearVelocity + Vector3.Cross(Spin, at - transform.position);

	private void Update()
	{
		if (ship.disabled || !ship.networked) return; // shot down, or the small one in the menu
		if (Time.timeSinceLevelLoad >= nextLook)
		{
			nextLook = Time.timeSinceLevelLoad + 0.25f;
			if (ship.IsServer)
			{
				Count();
				Tell();
			}
		}
		for (var b = bays.Length - 1; b >= 0; b--) bays[b].Update(Time.deltaTime); // the outer ones go first: they have furthest to fly (Wedge.Under)
		if (launched.Count > 0) NumberNew();
	}

	private void OnDestroy()
	{
		marks?.Clear();
		foreach (var drone in flying)
			if (drone.Craft is not null) Led.Remove(drone.Craft);
	}

	// ---- out

	internal static AircraftDefinition Model(string kit) => (AircraftDefinition)Cargo(kit).definition;

	private static MountedUnit Cargo(string kit) => Encyclopedia.WeaponLookup[kit].prefab.GetComponentInChildren<MountedUnit>(true);

	/// <summary>The real drone takes over from the one that was shown falling.</summary>
	internal void Launch(DroneTube tube, Vector3 at, Quaternion facing)
	{
		if (!ship.IsServer)
		{
			launched.Add((NumberOf(tube), at, Time.timeSinceLevelLoad));
			return;
		}
		var cargo = Cargo(tube.kit);
		var craft = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null, cargo.definition.unitPrefab, cargo.loadout, 0.6f, cargo.liveryKey, at.ToGlobalPosition(), facing,
			Moves(at) + facing * Vector3.Scale(Paths.Drop(Paths.Shown), new Vector3(-1f, -1f, 1f)), null, ship.NetworkHQ, null, 1f, 0.5f);
		if (craft == null) return;
		Led.Add(craft);
		if (!craft.simplePhysics) craft.SetSimplePhysics();
		Apart(craft);
		var drone = new Drone { Carrier = this, From = tube.Launcher, Kit = tube.kit, Number = NumberOf(tube), Craft = craft };
		Markings.Put(craft, drone.Number);
		MakeWay(drone.Number);
		if (waiting.Remove(drone.Number, out var duty)) drone.Duty = duty;
		else if (Arsenal.Guards(craft.definition)) drone.Duty = new Duty { Order = Order.Escort }; // round the ship
		drone.Home = drone.Duty.Order == Order.Recall;
		flying.Add(drone);
		StartCoroutine(TakeOver(drone));
	}

	// The host doesn't say which drone is which, but everyone sees the tube it left: it is the nearest one without a number.
	private void NumberNew()
	{
		for (var i = launched.Count - 1; i >= 0; i--)
		{
			var (number, at, when) = launched[i];
			var craft = UnitRegistry.allAircraft.Where(c => c != null && !c.disabled && c.NetworkHQ == ship.NetworkHQ && Arsenal.IsDrone(c.definition) && Markings.Of(c) == 0 && (c.transform.position - at).sqrMagnitude < 150f * 150f)
				.OrderBy(c => (c.transform.position - at).sqrMagnitude).FirstOrDefault();
			if (craft != null) Markings.Put(craft, number);
			if (craft != null || Time.timeSinceLevelLoad > when + 3f) launched.RemoveAt(i);
		}
	}

	// The game gives a new drone its pilot a moment after it appears.
	private static IEnumerator TakeOver(Drone drone)
	{
		var until = Time.timeSinceLevelLoad + 2f;
		while (drone.Craft != null && drone.Craft.pilots[0].currentState == null && Time.timeSinceLevelLoad < until) yield return new WaitForFixedUpdate();
		if (drone.Craft != null && !drone.Craft.disabled) drone.Craft.pilots[0].SwitchState(new Launching(drone));
	}

	// It passes close to the ship for a moment on each side; they must not touch each other.
	internal void Apart(Aircraft craft)
	{
		var hull = ship.partLookup.Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<Collider>(true)).Distinct().ToArray();
		foreach (var ours in craft.GetComponentsInChildren<Collider>(true))
			foreach (var theirs in hull)
				Physics.IgnoreCollision(ours, theirs);
	}

	// ---- home

	internal void Recall()
	{
		if (Guest) Ask(new Duty { Order = Order.Recall }, flying.Select(d => d.Number));
		else foreach (var drone in flying) Tell(drone, new Duty { Order = Order.Recall });
		Say(flying.Count == 0 ? "No drones are out" : $"{flying.Count} drone{(flying.Count == 1 ? "" : "s")} called back{(TooFast ? $", slow down to {UnitConverter.SpeedReading(Paths.Recall)} to take them aboard" : "")}");
	}

	private void Count()
	{
		if (Ship.Falls(ship)) { ship.Networkdisabled = true; return; } // Patches.cs makes it count as a kill
		for (var number = 1; number <= Tubes; number++)
			if (TubeOf(number) is { ammo: > 0 }) MakeWay(number);
		for (var i = flying.Count - 1; i >= 0; i--)
		{
			var drone = flying[i];
			if (drone.Craft == null || drone.Craft.disabled)
			{
				if (drone.Craft is not null) Led.Remove(drone.Craft);
				flying.RemoveAt(i);
				Lose(drone);
				continue;
			}
			var state = drone.Craft.pilots[0].currentState;
			if (state is null or Launching || (state is Returning back && (drone.Home || !back.MayTurnBack))) continue;
			if (!ComesHome(drone, state)) continue;
			var bay = Berths(drone).FirstOrDefault(Works);
			if (bay == null) continue;
			drone.Home = true;
			drone.Craft.pilots[0].SwitchState(new Returning(drone, bay));
			bay.Coming.Add(drone);
		}
		foreach (var bay in bays)
		{
			bay.Coming.RemoveAll(d => d.Craft == null || d.Craft.pilots[0].currentState is not Returning);
			if (bay.Incoming is { Gone: true }) bay.Incoming = null; // shot down on its way in
		}

		for (var i = rearming.Count - 1; i >= 0; i--)
		{
			var (drone, at) = rearming[i];
			if (Time.timeSinceLevelLoad < at) continue;
			var tube = Room(drone);
			if (tube == null) continue; // its launcher is gone: this one waits inside until there is room elsewhere
			rearming.RemoveAt(i);
			Renumber(drone, NumberOf(tube));
			Stand(tube, "rearmed");
		}
		Replace();
		LaunchHeld();
	}

	/// <summary>Its own bay, or else one that no other drone comes back to, those of its kind first; or any, when it has none left.</summary>
	private IEnumerable<Bay> Berths(Drone drone)
	{
		if (drone.Number <= Tubes && bays[drone.Number - 1].Coming.Count == 0) yield return bays[drone.Number - 1];
		foreach (var bay in bays.Where(b => b.Coming.Count == 0 && !b.Busy && !Taken(b.Number)).OrderBy(b => (b.Full ? 2 : 0) + (TubeOf(b.Number)?.kit == drone.Kit ? 0 : 1))) yield return bay;
	}

	internal bool Works(Bay bay) => !ship.disabled && bay.Whole && transform.up.y > 0.8f;

	/// <summary>Those that have an order go as soon as they can.</summary>
	private void LaunchHeld()
	{
		foreach (var number in waiting.Keys.ToList())
			if (TubeOf(number) is { CanFire: true } tube && Out(number) == null && !rearming.Any(r => r.Drone.Number == number)) Fire(tube);
	}

	// Their wings would overlap sideways. Cells of one row never do.
	private static bool Meet(Bay a, Bay b) => Mathf.Abs(a.Opening.x - b.Opening.x) < Paths.Width;

	// One that drops slides back and down through the ways in, with some room to spare.
	private static bool Crosses(Bay a, Bay b) => Mathf.Abs(a.Opening.x - b.Opening.x) < 1.5f * Paths.Width;

	/// <summary>They go in a ripple along each row, all groups at once, and none while another comes in beside or behind it (check/ways).</summary>
	internal bool MayDrop(Bay bay)
	{
		var now = Time.timeSinceLevelLoad;
		if (!Level || now < nextDrop || bays.Any(b => b != bay && (now < b.Dropped + (Meet(b, bay) ? Paths.Beside : b.Group == bay.Group ? Paths.Group : 0f) || (b.Incoming is { MayTurnBack: false } || b.Wanted) && Crosses(b, bay)))) return false;
		(nextDrop, bay.Dropped) = (now + Paths.Each, now);
		return true;
	}

	/// <summary>Level enough to let one go or to lead one in: no more than 20 degrees of bank.</summary>
	private bool Level => Mathf.Abs(transform.right.y) < 0.342f;

	/// <summary>To catch drones.</summary>
	internal bool TooFast => ship.speed > Paths.Catching;

	/// <summary>The way in to this bay is free: nobody is about to be dropped into it. Others may come in beside it, each in line with its own cell.</summary>
	internal bool MayLineUp(Bay bay) => Level && !TooFast && !bay.Busy && !bays.Any(b => b.Dropping && Crosses(b, bay));

	internal void TakeAboard(Drone drone, Bay bay, Vector3 off)
	{
		var craft = drone.Craft;
		flying.Remove(drone);
		Led.Remove(craft);
		bay.Receive(Model(drone.Kit), off, drone.Number);
		bay.Incoming = null;
		if (stock > 0)
		{
			Reload(drone);
			Say($"Drone {drone.Number} aboard, {stock} loads of weapons left");
		}
		else
		{
			dry.Add(drone);
			waiting.Remove(drone.Number);
			ship.RequestRearm();
			Say($"Drone {drone.Number} aboard, but there are no weapons left for it");
		}
		var camera = SceneSingleton<CameraStateManager>.i;
		if (camera != null && camera.followingUnit == craft) camera.SetFollowingUnit(ship);
		// Home, not lost; and with all its parts at once, as the C-75 Mothership mod does it.
		craft.NetworkunitState = Unit.UnitState.Returned;
		craft.Networkdisabled = true;
		foreach (var part in craft.partLookup) if (part != null) Destroy(part.gameObject);
		Destroy(craft.gameObject);
	}
}
