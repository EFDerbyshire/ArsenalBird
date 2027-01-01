using UnityEngine;

namespace ArsenalBirdTest;

// The way of a drone out of its cell and back up to it, without the game: check/ways flies both. Metres and seconds as seen from the ship: right, up, ahead.
internal static class Paths
{
	// ---- out: let go upside down it falls clear of the wing and back a little, unfolds, rolls upright and draws ahead
	internal const float Shown = 2.6f; // s for which it is only looks (Bays.cs)
	internal const float Free = 6.5f; // s after which its own pilot has it
	internal const float Recall = 154.4f; // m/s: 300 knots, what her captain is told to fly for it
	internal const float Catching = 175f; // m/s (340 knots): faster than that none can be led home, the drones have too little speed to spare
	private const float Sinks = 6f, Falls = 9f, Back = 14f, Gains = 8.2f, RollFrom = 2.7f, RollTo = 4.1f; // m/s2, m/s, m/s, m/s2, s, s

	internal static Vector3 Drop(float age) => new(0f, -Mathf.Min(Falls, Sinks * age), age < 3.2f ? -Back * Mathf.Sin(Mathf.PI * age / 3.2f) : Gains * (Mathf.Min(age, Free) - 3.2f));

	/// <summary>s after which its own pilot has it.</summary>
	internal const float Leaves = Free + 6f;

	// ---- many at once: cells of one row lie far enough apart for open wings, whenever they go or come; those of the two rows don't
	internal const float Each = 0.1f, Group = 0.35f, Beside = 1.2f; // s between any two that drop, two of a group, and two whose cells overlap sideways (check/ways swarm)
	internal const float Width = 8.5f; // m: what one with open wings needs to the side

	/// <summary>How those let go spread out under her before their own pilots take them, m/s: like a fan, each further out than the next one in, every other one lower, and the inner groups under the outer ones. So none crosses another's way, in whatever order they go. bay: from 0.</summary>
	internal static Vector3 Fan(int bay, bool port, float age)
	{
		var by = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4.3f, 5.5f, age)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Leaves - 1.5f, Leaves, age))) / 6.8f;
		var along = bay % 20 + bay / 40 * 20 + 1; // of her forty on that side
		return new Vector3(along * (port ? -5f : 5f), -15f * (bay % 2) - (bay < 40 ? 45f : 0f), 0f) * by;
	}

	/// <summary>Degrees it still hangs over.</summary>
	internal static float Over(float age) => 180f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RollFrom, RollTo, age)));

	// ---- back: from a place behind and below, in under the cell, over on its back, and straight up
	internal const float Window = 0.35f; // m: so close the cell has it
	private const float Fastest = 26f, Harder = 12f, Waits = 22f; // m/s over the ship's speed; m/s2; m
	private const float Faster = 60f, Brakes = 5f, Arrives = 5f; // while she flies steadily: m/s over her speed; m/s2; m/s at which it comes up to the cell

	/// <summary>m below where its cell takes it, on the last metres. Those of the front row pass under the rear one.</summary>
	private static float Under(int row) => row % 2 == 0 ? 13f : 4.5f;

	// How much deeper the way in lies that far behind: the same for a whole group, so that they come up as one. It leads through all their waiting places.
	private static float Deep(float behind) => behind < 40f ? 0f : behind < 320f ? Steep * (behind - 40f) * (behind - 40f) / 560f : Steep * (behind - 180f);
	private static float Slope(float behind) => Steep * Mathf.Clamp01((behind - 40f) / 280f);
	private const float Steep = 12f / 70f;

	/// <summary>Where it waits its turn, from where its cell takes it. row: its bay in its group, from 0.</summary>
	internal static Vector3 Station(int row) => new(0f, -Under(row) - Deep(530f + 70f * Rank(row)), -530f - 70f * Rank(row));

	// Ten places, each lower and further back than the last. From the eleventh bay on, some 50 m along the wing, the same again half a place on.
	private static float Rank(int row) => row % 10 + 0.5f * (row / 10 % 2);

	internal const float Close = 220f, Slow = 50f; // m from its place there, and m/s past it, from where it can be led

	/// <summary>How to fly there on its own, seen from the ship with her nose level: a velocity in the air, not against her. off: where it is, from where its cell takes it, which is x m out; hers: her speed.</summary>
	internal static Vector3 Join(Vector3 off, float x, int row, Vector3 hers)
	{
		var station = Station(row);
		var miss = station - off;
		Vector3 Lead(Vector3 to, float speed)
		{
			var t = to.magnitude / speed;
			return (to + hers * Mathf.Min(t, 40f)).normalized * speed;
		}
		if (miss.z < -250f)
		{
			// Ahead of its place: back past her side, well outside and below the wing, to a point far behind.
			var side = Mathf.Sign(Mathf.Abs(off.x + x) > 200f * Ship.Scale ? off.x + x : x);
			return Lead(new Vector3(side * (1000f + 300f * Ship.Scale) - x, station.y - (Mathf.Abs(x) < 115f * Ship.Scale ? 80f : 230f), -2600f - 60f * Rank(row)) - off, 180f);
		}
		if (miss.magnitude > 3500f) return Lead(miss + Vector3.back * 600f, 230f);
		// It can't slow down by more than some 1.2 m/s2 (Wedge.cs).
		var closes = Mathf.Sign(miss.z) * Mathf.Min(Mathf.Abs(miss.z) * 0.09f, Mathf.Sqrt(1.8f * Mathf.Abs(miss.z)));
		return hers + new Vector3(Mathf.Clamp(miss.x * 0.12f, -60f, 60f), Mathf.Clamp(miss.y * 0.12f, -30f, 30f), Mathf.Clamp(closes, -15f, 110f));
	}

	internal const float Fights = 3f; // how much more it counts for one in a fight, which turns hard (check/home)

	/// <summary>Keeps two apart on their way: what one adds to its velocity for another. away: from the other to it; faster: its velocity against the other's; led: both close to their waiting places, which lie some 35 m apart.</summary>
	internal static Vector3 Push(Vector3 away, Vector3 faster, bool led = false)
	{
		float near = led ? 33f : 80f, pass = 45f;
		var push = away.sqrMagnitude is var far and > 0.01f && far < near * near ? away.normalized * (25f * (1f - Mathf.Sqrt(far) / near)) : Vector3.zero;
		var when = -Vector3.Dot(away, faster) / Mathf.Max(faster.sqrMagnitude, 1f);
		if (when is < 0f or > 6f || faster.sqrMagnitude < 100f) return push;
		var misses = away + faster * when; // how far apart they will be when they pass
		if (misses.sqrMagnitude > pass * pass) return push;
		return push + (misses.sqrMagnitude > 1f ? misses.normalized : Vector3.Cross(faster, Vector3.up).normalized) * (35f * (1f - misses.magnitude / pass));
	}

	/// <summary>Whether one of their own would be where rounds fired now go. there: where it is from the gun; goes: its velocity against the gun's; aim: where that points; rounds: m/s; reach: m.</summary>
	internal static bool InTheWay(Vector3 there, Vector3 goes, Vector3 aim, float rounds, float reach)
	{
		var when = Vector3.Dot(there, aim) / Mathf.Max(rounds - Vector3.Dot(goes, aim), 1f);
		if (when < 0f || when * rounds > reach) return false;
		var meets = there + goes * when;
		return (meets - aim * Vector3.Dot(meets, aim)).magnitude < 12f + 0.015f * when * rounds; // its wings, and how far the rounds scatter
	}

	/// <summary>Over or under her on its own it gets up or down first. from: where it is, goes: how it moves, both as seen from her, bank and all; up: how fast it wants to.</summary>
	internal static float Clear(Vector3 from, Vector3 goes, float up)
	{
		if (Mathf.Abs(from.x) > 500f + 400f * Ship.Scale || from.z + 4f * Mathf.Max(goes.z, 0f) < -460f || from.z > 2000f) return up;
		float side = Mathf.Sign(from.y), high = from.y * side, soon = high + 4f * goes.y * side;
		return Mathf.Min(high, soon) < 80f + 50f * Ship.Scale ? side * 45f : up;
	}

	/// <summary>Degrees it has turned on its back. z: where it is, from under its cell.</summary>
	internal static float Turned(float z) => 180f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-17f, -6f, z));

	/// <summary>Its next speed. off: where it is, from where the cell takes it. ready: that is free; else it waits a little way behind. lane: it is in line with its cell, below it; until then it stays as far behind as its waiting place. calm: 1 while she flies straight and steady, then it comes in fast; 0 while she is thrown about, then it waits.</summary>
	internal static Vector3 Step(Vector3 off, Vector3 speed, int row, bool ready, ref bool lane, float calm, float dt)
	{
		float behind = Mathf.Max(-off.z, 0f), y = -Under(row) - Deep(behind);
		var stays = calm <= 0f && behind > 9f; // she is being thrown about: all but those that are almost in wait for her further down
		if (stays) (ready, y) = (false, y - 25f);
		if (!lane && Mathf.Abs(off.x) < 1f && Mathf.Abs(speed.x) < 1.5f && Mathf.Abs(y - off.y) < 1f) lane = true;
		if (!lane) calm = 0f; // among the others there it goes slowly
		float z = lane ? ready ? off.z : off.z + Waits : Mathf.Max(off.z - Station(row).z, -60f), far = Mathf.Abs(z);
		float slow = Mathf.Min(far * 0.2f + 0.6f, Fastest), fast = Mathf.Min(Mathf.Min(far * 2.5f + 0.2f, Mathf.Sqrt(2f * Brakes * far)), Faster);
		var ahead = far < Mathf.Lerp(0.3f, 0.1f, calm) ? -z : -Mathf.Sign(z) * Mathf.Lerp(slow, fast, calm);
		Vector3 want;
		// Straight up into it, the last of it: fast, it starts up while it still draws level, but never gets there before it is level.
		float from = Mathf.Lerp(0.6f, row % 2 == 0 ? 5f : 9f, calm), early = Mathf.Lerp(0f, 0.3f, calm) * Mathf.Max(-off.y, 0f);
		if (ready && Mathf.Abs(off.z) < from && Mathf.Abs(off.x) < 0.5f)
		{
			float rise = Mathf.Lerp(Mathf.Clamp(-off.y * 0.8f, 0.3f, 2.4f), Mathf.Min(Mathf.Sqrt(Arrives * Arrives + 12f * Mathf.Max(-off.y, 0f)), 9f), calm);
			if (Mathf.Abs(off.z) > early + 0.25f && calm > 0f) rise = 0f;
			want = new Vector3(-off.x * Mathf.Lerp(1f, 2.5f, calm), off.y < 0f ? rise : -Mathf.Clamp(off.y * 0.8f, 0.3f, 2.4f), ahead);
		}
		else
		{
			var most = lane ? 10f : 25f;
			want = new Vector3(Mathf.Clamp(-off.x * 0.5f, -most, most), Mathf.Clamp((y - off.y) * 0.8f, -14f, 14f) + Slope(behind) * Mathf.Max(speed.z, 0f), ahead);
		}
		return speed + Vector3.ClampMagnitude((want - speed) / Mathf.Lerp(0.4f, 0.15f, calm), Mathf.Lerp(Harder, 22f, calm)) * dt;
	}
}
