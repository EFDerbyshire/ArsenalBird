// The wedge that escorts fly behind an aeroplane. Adapted from the C-75 Mothership mod, EscortPilot.cs: Copyright (c) 2026 0reo1, MIT License (LICENSE-C-75-Mothership.txt).
using UnityEngine;

namespace ArsenalBirdTest;

// The sums of the wedge, without the game's autopilot (check/wedge flies them).
internal static class Wedge
{
	internal const float Slowest = 95f; // m/s: slower than that they circle

	/// <summary>A place in it: metres right, up, ahead. The two sides in turn, each further out and back, and a little higher.</summary>
	internal static Vector3 Spot(int slot, float size)
	{
		var row = slot / 2 + 1;
		return new Vector3((slot % 2 == 0 ? 1f : -1f) * (size + 100f * row), 12f * row, -size - 100f * row);
	}

	/// <summary>The same with their own ship: beside and well under her wings, out of the way of those that leave or come home. Each on the side its own cell is on, and the further out that is, the further out its place; the inner twenty lower, since they pass under the others: so none has to cross another's way.</summary>
	internal static Vector3 Under(int number)
	{
		int bay = number - 1, out_ = bay % 20 + bay / 40 * 20, column = out_ / 5;
		return new Vector3((bay / 20 % 2 == 0 ? 1f : -1f) * (250f + 300f * Ship.Scale + 26f * out_), -380f - 12f * ((out_ + 20) % 40), 200f - 60f * column - 150f * (out_ % 5));
	}

	/// <summary>Where to fly, as a velocity. rel: to its place; v: the leader's velocity; turn: how fast that turns to the right, rad/s.</summary>
	internal static Vector3 Keep(Vector3 rel, Vector3 v, Vector3 place, float turn)
	{
		Vector3 ahead = new Vector3(v.x, 0f, v.z).normalized, right = Vector3.Cross(Vector3.up, ahead);
		var along = Vector3.Dot(rel, ahead);
		var side = rel - ahead * along;
		// Its place moves with the turn; the drone answers some three seconds late; and it can't slow down by more than some 1.2 m/s².
		var moving = Turned(v + Vector3.Cross(Vector3.up * turn, right * place.x + ahead * place.z), turn * 2.8f);
		var close = Mathf.Sign(along) * Mathf.Min(Mathf.Abs(along) * 0.09f, Mathf.Sqrt(2.4f * Mathf.Abs(along)));
		return moving + ahead * Mathf.Clamp(close, -50f, 80f) + Vector3.ClampMagnitude(new Vector3(side.x, 0f, side.z) * 0.12f, 65f) + Vector3.up * Mathf.Clamp(side.y * 0.15f, -30f, 30f);
	}

	/// <summary>From further off: to where its place will be when it gets there, no faster than it can still lose on the way.</summary>
	internal static Vector3 Meet(float mine, Vector3 rel, Vector3 v, out float speed)
	{
		mine = Mathf.Max(mine, 230f);
		float a = v.sqrMagnitude - mine * mine, b = 2f * Vector3.Dot(rel, v), c = rel.sqrMagnitude, d = b * b - 4f * a * c;
		var t = Mathf.Clamp(a < -1f && d > 0f ? (-b - Mathf.Sqrt(d)) / (2f * a) : 25f, 5f, 180f);
		speed = v.magnitude + 1.7f * t;
		return rel + v * t;
	}

	/// <summary>Those still on their way in stay above the others, each at its own height; the same in a turn, where they slide towards their leader and each other.</summary>
	internal static float Above(int slot, float far, float turn) => Mathf.Clamp01(Mathf.Max((far - 150f) / 300f, Mathf.Abs(turn) * 8f)) * (50f + 40f * slot);

	private static Vector3 Turned(Vector3 v, float angle)
	{
		float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
		return new Vector3(v.x * cos + v.z * sin, v.y, v.z * cos - v.x * sin);
	}
}

internal sealed partial class Circling
{
	private const float Low = 500f, AsLow = 400f, Clear = 60f; // m over the ground: low; its leader so little higher; no lower than this
	private bool beside;
	private float heading = float.NaN, turning;

	/// <summary>Beside an aeroplane while that flies fast enough for a drone; everything else is circled.</summary>
	private bool Beside(Unit charge)
	{
		beside = charge is Aircraft { pilots: { Length: > 0 } pilots } && pilots[0].pilotType == Pilot.PilotType.Plane && charge.speed > (beside ? Wedge.Slowest : 110f) && charge.radarAlt > (beside ? 30f : 60f);
		if (!beside) heading = float.NaN;
		return beside;
	}

	private void Accompany(Aircraft leader, Vector3 place, bool above)
	{
		Vector3 v = leader.rb.linearVelocity, ahead = new Vector3(v.x, 0f, v.z).normalized, right = Vector3.Cross(Vector3.up, ahead);
		var rel = leader.transform.position + right * place.x + Vector3.up * place.y + ahead * place.z - aircraft.transform.position;
		var far = rel.magnitude;
		var now = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
		turning = float.IsNaN(heading) ? 0f : Mathf.Lerp(turning, Mathf.Clamp(Mathf.DeltaAngle(heading, now) * Mathf.Deg2Rad / Time.fixedDeltaTime, -0.15f, 0.15f), Time.fixedDeltaTime * 1.5f);
		heading = now;
		if (above) rel.y += Wedge.Above(drone.Slot, far, turning);
		if (far > 3000f)
		{
			var way = Wedge.Meet(aircraft.speed, rel, v, out var speed);
			Steer(way, speed, true, rel.y);
			return;
		}
		var to = Wedge.Keep(rel, v, place, turning);
		if (!above && far > 60f) to += Others(aircraft.rb.position);
		if (aircraft.radarAlt < Clear) to.y = Mathf.Max(to.y, (Clear - aircraft.radarAlt) * 0.3f);
		Steer(to * 6f, Mathf.Max(to.magnitude, Wedge.Slowest), false, 0f);
	}

	private void Steer(Vector3 aim, float speed, bool far, float up)
	{
		trim = Mathf.Clamp(trim + (speed - aircraft.speed) * 0.006f * Time.fixedDeltaTime, 0.2f, 0.95f);
		controlInputs.throttle = Mathf.Clamp01(trim + (speed - aircraft.speed) * 0.05f);
		controlInputs.customAxis1 = 1f;
		controlInputs.brake = 0f;
		var flat = new Vector2(aim.x, aim.z).magnitude;
		// Low, with some way to go: along the ground if its leader is down there too, else up first, clear of the hills.
		var low = far && aircraft.radarAlt < Low && up < AsLow;
		if (far && aircraft.radarAlt < Low && !low) aim.y = Mathf.Max(aim.y, flat * 0.25f);
		// Down no faster than it can still level off from, 40 m over the ground.
		var most = Mathf.Sqrt(10f * Mathf.Max(aircraft.radarAlt - 40f, 0f)) + 3f;
		if (aim.y < 0f && flat > 1f) aim.y = Mathf.Max(aim.y, -flat * Mathf.Tan(Mathf.Asin(Mathf.Min(most / Mathf.Max(aircraft.speed, 60f), 0.95f))));
		aircraft.autopilot.AutoAim((aircraft.transform.position + aim).ToGlobalPosition(), aimVelocity: true, ignoreCollisions: false, runwayAlign: false, 0.9f, 120f, followTerrain: low, low ? 200f : 0f, Vector3.zero);
	}
}
