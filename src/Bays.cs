using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ArsenalBirdTest;

/// <summary>A group of bays, that hold one kind of drone.</summary>
internal sealed class Launcher
{
	public string Name;
	public readonly DroneTube[] Tubes = new DroneTube[Carrier.Each];
}

// One cell under the wing: an open recess with a rack across it, no doors and no arm. A drone comes up to it on its back with open wings, folds them and sticks to the rack ("magnetically
// (or magically)"), stands there for all to see, and drops out again as it is, upside down. Every player's machine shows that for itself.
internal sealed class Bay
{
	internal const float Rack = 4.3f, Below = 2f; // m over its opening: what the belly rests against; m under it: where the real drone gives way to the one in the cell
	private const float Rises = 1.6f, Folded = 0.9f; // s; the share of that by which its wings are folded
	private const float Near = 2500f; // m from the camera within which the drones inside are drawn
	private enum Stage { Rest, Drop, Rise }

	public readonly int Number;
	public readonly Vector3 Opening; // its middle, on the ship
	public readonly List<Drone> Coming = new(); // the drone that is on its way to it; a list only because the panel and Remote.cs like one
	public Returning Incoming;

	private readonly Carrier carrier;
	private readonly UnitPart section;
	private readonly Launcher launcher;
	private readonly int place;
	private Stage stage;
	private float age; // s since it began to drop or to rise
	private Puppet puppet;
	private Vector3 off; // how far it was from its place when it was taken, and how far it has fallen
	private float grace, nextLook, nextCheck;
	private Aircraft seen; // on the other players' machines: the drone that is close to it
	private float near;
	private int number;

	public Bay(Carrier carrier, int number, UnitPart section, Vector3 opening, Launcher launcher)
	{
		(this.carrier, Number, this.section, Opening, this.launcher, place) = (carrier, number, section, opening, launcher, (number - 1) % Carrier.Each);
		nextCheck = Time.timeSinceLevelLoad + number * 0.02f; // not all in one frame
	}

	public float Dropped = -99f; // when the last one went
	public int Group => (Number - 1) / Carrier.Each;
	public int Row => place;
	public bool Whole => !Ship.Gone(section);
	private DroneTube Tube => launcher.Tubes[place];

	/// <summary>Where a drone is taken, on the ship.</summary>
	public Vector3 Hold => Opening + Vector3.down * Below;

	/// <summary>A drone is close to it.</summary>
	public bool Wanted => Time.timeSinceLevelLoad < grace;

	/// <summary>A drone is rising into it or dropping out.</summary>
	public bool Busy => stage != Stage.Rest;
	public bool Dropping => stage == Stage.Drop || Tube is { Leaving: true };

	/// <summary>One stands in it.</summary>
	public bool Full => puppet != null;

	/// <summary>Nobody else here for a second more.</summary>
	public void Expect() => grace = Time.timeSinceLevelLoad + 1f;

	/// <summary>The cell has it: from now on it is only looks.</summary>
	public void Receive(AircraftDefinition kind, Vector3 from, int painted)
	{
		puppet?.Remove();
		puppet = new Puppet(kind, section.transform, painted);
		(stage, age, off, grace) = (Stage.Rise, 0f, from, 0f);
		Pose();
	}

	public void Update(float dt)
	{
		if (!Whole)
		{
			Stop();
			return;
		}
		if (!carrier.ship.IsServer) Watch();
		switch (stage)
		{
			case Stage.Rest:
				if (Tube is { Leaving: true } && carrier.MayDrop(this))
				{
					Stand(Carrier.Model(Tube.kit));
					(stage, age, off) = (Stage.Drop, 0f, Vector3.zero);
					break;
				}
				if (Time.timeSinceLevelLoad < nextCheck) return;
				nextCheck = Time.timeSinceLevelLoad + 0.5f;
				if (Tube is { Leaving: false } && !carrier.Inside(Number)) Clear();
				else if (Tube != null) Stand(Carrier.Model(Tube.kit));
				if (puppet != null) puppet.Show(Seen());
				return;
			case Stage.Drop:
				for (var left = dt; left > 0f; left -= 0.02f) // in short steps, so that it falls alike on every machine
				{
					var step = Mathf.Min(left, 0.02f);
					age += step;
					off += Paths.Drop(age) * step;
				}
				if (age < Paths.Shown) break;
				Pose();
				var (at, facing) = (puppet.Root.position, puppet.Root.rotation);
				Clear();
				Settle();
				Tube.Leaving = false;
				carrier.Launch(Tube, at, facing);
				return;
			case Stage.Rise:
				age += dt;
				off = Vector3.MoveTowards(off, Vector3.zero, dt);
				if (age >= Rises) Settle();
				break;
		}
		Pose();
	}

	// What is known of the drones inside comes a little late to the other machines.
	private void Settle() => (stage, off, nextCheck) = (Stage.Rest, Vector3.zero, Time.timeSinceLevelLoad + 3f);

	private void Stand(AircraftDefinition kind)
	{
		if (puppet != null && puppet.Kind == kind && puppet.Number == Number) return;
		Clear();
		puppet = new Puppet(kind, section.transform, Number);
		(age, off) = (Rises, Vector3.zero);
		Pose();
	}

	private void Clear()
	{
		puppet?.Remove();
		puppet = null;
	}

	/// <summary>From above the wing hides them all.</summary>
	private bool Seen()
	{
		var camera = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : null;
		if (camera == null) return true;
		var from = carrier.transform.InverseTransformPoint(camera.transform.position) - Opening;
		return from.y < 1f && from.sqrMagnitude < Near * Near;
	}

	private void Stop()
	{
		Clear();
		if (Tube != null) Tube.Leaving = false;
		stage = Stage.Rest;
	}

	private void Pose()
	{
		if (puppet == null) return;
		puppet.Show(true);
		float up = stage == Stage.Rise ? 1f - Mathf.Pow(1f - Mathf.Clamp01(age / Rises), 2f) : 1f; // it comes up with some speed
		puppet.Spread(stage switch
		{
			Stage.Drop => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.7f, Paths.Shown, age)),
			Stage.Rise => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, Folded, age / Rises)),
			_ => 0f
		});
		puppet.Root.position = carrier.transform.TransformPoint(Opening + Vector3.up * Mathf.Lerp(-Below, Rack - puppet.Fit.Belly, up) + off);
		puppet.Root.rotation = carrier.transform.rotation * Quaternion.Euler(0f, 0f, 180f);
	}

	// The host doesn't tell the others which cell a drone flies to: they see it come up under one. And when it is gone, close to it, the cell has it.
	private void Watch()
	{
		if (seen is not null)
		{
			if (seen != null && !seen.disabled)
			{
				var from = carrier.transform.InverseTransformPoint(seen.transform.position) - Hold;
				(near, kind, number) = (from.magnitude, seen.definition, Markings.Of(seen));
				if (from.z > -160f && from.z < 6f && Mathf.Abs(from.x) < 2f && from.y is > -35f and < 3f) Expect();
				else seen = null;
			}
			else
			{
				if (near < 4f) Receive(kind, Vector3.zero, number > 0 ? number : Number);
				seen = null;
			}
			return;
		}
		if (stage != Stage.Rest || Time.timeSinceLevelLoad < nextLook) return;
		nextLook = Time.timeSinceLevelLoad + 0.25f;
		foreach (var craft in UnitRegistry.allAircraft)
		{
			if (craft == null || craft.disabled || craft.NetworkHQ != carrier.ship.NetworkHQ || !Arsenal.IsDrone(craft.definition)) continue;
			var from = carrier.transform.InverseTransformPoint(craft.transform.position) - Hold;
			if (!(from.z > -150f && from.z < -2f && Mathf.Abs(from.x) < 1.5f && from.y is > -30f and < 1f)) continue;
			var over = Vector3.Dot(craft.rb.linearVelocity - carrier.ship.rb.linearVelocity, carrier.transform.forward);
			if (over is < 0f or > 45f) continue;
			seen = craft;
			return;
		}
	}

	private AircraftDefinition kind;
}
