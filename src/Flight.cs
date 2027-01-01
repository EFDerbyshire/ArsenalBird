using UnityEngine;

namespace ArsenalBirdTest;

// Flies her as a very heavy aeroplane. Lift and drag come from the angle her wing meets the air at, thrust from the engines that still run, and her flight computer
// turns the stick into a rate of climbing and rolling, like that of the game's own aircraft: let go, she keeps the way and the bank she has.
// Only the machine of whoever flies her moves her; the others follow.
internal sealed class Flight : MonoBehaviour
{
	internal const float Cruise = 267.5f, CruiseThrottle = 0.77f; // m/s: 520 knots

	private const float G = 9.81f, Weight = Ship.Mass * G;
	// Wing: lift for each radian, angle without lift, where it stalls, area. At 520 knots she lies level, at 300 with the nose two degrees up, and she stalls below some 65 m/s.
	private const float Area = 25000f * Ship.Scale * Ship.Scale, Slope = 5f, NoLift = -1.5f * Mathf.Deg2Rad, MostLift = 1.5f, LeastLift = -0.6f, HeldLift = 1.3f;
	private const float Drag = 0.03f, LiftDrag = 0.0277f, StallDrag = 1.2f, SideForce = 0.6f, SideDrag = 0.5f, Brakes = 0.02f; // the last with the throttle shut
	internal const float Thrust = 30.3e6f * Ship.Scale * Ship.Scale;
	private const float Top = 298f; // N at that speed, 10,000 ft up; the slower she is the more her propellers pull
	private const float Spool = 0.3f; // share of the power a second
	// What the flight computer asks for, and how hard the controls can answer.
	internal const float PullG = 0.6f, Rolls = 6f * Mathf.Deg2Rad; // g more or less than level; rad/s
	private const float Pull = PullG * G, PushDown = 0.3f * G, Steepest = 15f * Mathf.Deg2Rad, Slips = 6f * Mathf.Deg2Rad;
	private const float Load = 1.92f; // g: what SmoothAutopilot is told she bears; it banks 30 degrees with that
	internal const float MostBank = 45f;
	private static readonly Vector3 controls = new Vector3(3f, 1.5f, 4f) * Mathf.Deg2Rad; // rad/s2 at 200 knots
	private const float Never = 330f; // m/s: she won't dive faster
	private const float Ceiling = 9100f, Floor = 200f; // m, m over the ground under and ahead of her
	private static readonly float[] ahead = { 0f, 500f, 1000f, 1700f, 2600f, 3800f, 5200f, 7000f, 9000f, 12000f, 16000f, 21000f }, beside = { -260f * Ship.Scale, 0f, 260f * Ship.Scale }; // m

	public Aircraft aircraft;
	public Motor[] motors;
	public UnitPart[] wings;
	public float[] shares, outs; // of the lift, for each of those; m to starboard

	/// <summary>What her engines give now, 0 to 1.</summary>
	internal float Power { get; private set; } = -1f;

	private float holdWay = float.NaN, holdHeight = float.NaN, ground, steep, nextLook, lost, fallSpeed, fallTurn, fallBank, fallClimb;
	private Vector3 trim;

	/// <summary>How hard her controls work now about each of her axes, -1 to 1, in the sense of gains below. Only where she is simulated.</summary>
	internal Vector3 Works { get; private set; }

	private static readonly Vector3 gusts = new Vector3(0.35f, 0.2f, 0.8f) * Mathf.Deg2Rad; // rad/s2 for each m/s of turbulence
	private const float Roughest = 8f; // m/s, so that her controls always win

	// The mission's turbulence rocks her, slowly, as large as she is.
	private static Vector3 Shake() => Rough() * Vector3.Scale(gusts, new Vector3(Gust(11.3f, 1f), Gust(47.7f, 1f), Gust(83.1f, 1f)));

	/// <summary>m/s of turbulence, by the mission's weather.</summary>
	internal static float Rough()
	{
		var level = NetworkSceneSingleton<LevelInfo>.i;
		return level == null ? 0f : Mathf.Min(level.GetTurbulence() * Mathf.Max(level.GetWind().magnitude, 10f), Roughest);
	}

	/// <summary>About -1 to 1, never at rest; another row is another gust.</summary>
	internal static float Gust(float row, float quick)
	{
		var now = Time.timeSinceLevelLoad * quick;
		return 1.4f * (Mathf.PerlinNoise(now * 0.4f, row) + 0.5f * Mathf.PerlinNoise(now, row + 5f) - 0.75f);
	}

	private static float Curve(float angle)
	{
		var lift = Slope * (angle - NoLift);
		if (lift > MostLift) return Mathf.Max(MostLift - (lift - MostLift) * 0.6f, 0.5f);
		return lift < LeastLift ? Mathf.Min(LeastLift - (lift - LeastLift) * 0.6f, -0.2f) : lift;
	}

	private void Look(float speed)
	{
		if (Time.timeSinceLevelLoad < nextLook) return;
		nextLook = Time.timeSinceLevelLoad + 0.5f;
		Vector3 way = Quaternion.Euler(0f, transform.eulerAngles.y, 0f) * Vector3.forward, side = new(way.z, 0f, -way.x);
		var highest = Datum.LocalSeaY;
		steep = 0f;
		foreach (var far in ahead)
			foreach (var x in beside)
			{
				var at = transform.position + way * far + side * x;
				at.y = Datum.LocalSeaY + 12000f;
				if (!Physics.Raycast(at, Vector3.down, out var hit, 12000f, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore)) continue;
				if (far < Mathf.Max(3000f, 18f * speed)) highest = Mathf.Max(highest, hit.point.y);
				steep = Mathf.Max(steep, (hit.point.y + Floor - transform.position.y) / Mathf.Max((far - 600f) / speed, 3f));
			}
		ground = highest - Datum.LocalSeaY;
	}

	// The ground, a building or a cliff. The game's own way of telling how hard that was needs the sums her parts are left out of (Patches.cs).
	private void OnCollisionEnter(Collision hit)
	{
		if (hit.body != null || !aircraft.networked || !aircraft.LocalSim || aircraft.disabled) return;
		var hard = Mathf.Abs(Vector3.Dot(hit.relativeVelocity, hit.GetContact(0).normal));
		if (hard < 15f) return;
		var middle = wings[0];
		if (aircraft.IsServer) middle.TakeDamage(0f, 0f, 1f, 0f, 200f, PersistentID.None);
		else aircraft.Damage(middle.id, new DamageInfo(0f, 0f, 0f, 200f));
	}

	// SmoothAutopilot works out from the game's own fly-by-wire figures how fast she turns for how much stick. These make its sums (Laws.StickPitchRate and StickRollRate) come out at what she does.
	private void Tell(float speed)
	{
		var wire = aircraft.GetControlsFilter().flyByWire;
		(wire.gLimitPositive, wire.cornerSpeed, wire.limitFactorSmoothed, wire.maxPitchAngularVel) = (Load, speed * Mathf.Sqrt(aircraft.airDensity / 1.225f), 0f, Pull / speed);
		(wire.maxRollAngularVel, wire.maxRollSpeed, wire.rollTightness) = (Rolls, 1f, 100f);
	}

	private void FixedUpdate()
	{
		var body = aircraft.rb;
		if (body == null || !aircraft.networked) return; // the menu shows one that stands still
		var inputs = aircraft.GetInputs();
		var dt = Time.fixedDeltaTime;
		if (Power < 0f) Power = CruiseThrottle;
		Power = Mathf.MoveTowards(Power, aircraft.disabled ? 0f : Mathf.Clamp01(inputs.throttle), Spool * dt);
		if (!aircraft.LocalSim) return;
		body.useGravity = false; // it is in the sums below
		var height = transform.position.y - Datum.LocalSeaY;
		if (aircraft.disabled) { Fall(body, height, dt); return; }

		var velocity = body.linearVelocity;
		var speed = Mathf.Max(velocity.magnitude, 1f);
		Look(speed);
		Tell(speed);
		var turned = body.rotation;
		Vector3 right = turned * Vector3.right, up = turned * Vector3.up, nose = turned * Vector3.forward, way = velocity / speed;
		var local = Quaternion.Inverse(turned) * velocity;
		float attack = Mathf.Atan2(-local.y, Mathf.Max(local.z, 1f)), slip = Mathf.Atan2(local.x, Mathf.Max(local.z, 1f));
		var press = 0.5f * aircraft.airDensity * speed * speed; // Pa

		// ---- forces
		float whole = 0f, lean = 0f;
		for (var i = 0; i < wings.Length; i++)
			if (Ship.Gone(wings[i])) lean += shares[i] * outs[i];
			else whole += shares[i];
		float lift = Curve(attack), over = Mathf.Max(Slope * (attack - NoLift) - MostLift, 0f) / Slope;
		var drag = Drag + LiftDrag * lift * lift + StallDrag * over + SideDrag * slip * slip + 0.02f * (1f - whole) // a torn wing drags
			+ (inputs.throttle < 0.02f ? Brakes * Mathf.Clamp01((speed - 110f) / 40f) : 0f);
		float pulls = Pulls(speed), thrust = 0f, swing = 0f;
		foreach (var motor in motors)
		{
			if (!motor.Runs) continue;
			thrust += motor.share * pulls * Power;
			swing += motor.share * pulls * Power * motor.Out;
		}
		var force = Vector3.Cross(way, right).normalized * (lift * whole * press * Area) - way * (drag * press * Area) - right * (SideForce * slip * press * Area) + nose * thrust + Vector3.down * Weight;

		// ---- the flight computer: how fast her way should bend up or down
		var climbs = Mathf.Asin(Mathf.Clamp(way.y, -1f, 1f));
		var bank = Mathf.Asin(Mathf.Clamp(-right.y, -1f, 1f));
		float bend, stick = -inputs.pitch; // the game's stick is positive forward
		if (Mathf.Abs(stick) > 0.03f)
		{
			bend = stick * (stick > 0f ? Pull : PushDown) / speed;
			(holdWay, holdHeight) = (float.NaN, float.NaN);
		}
		else
		{
			if (float.IsNaN(holdWay)) holdWay = Mathf.Abs(climbs) < 0.6f * Mathf.Deg2Rad ? 0f : climbs;
			if (holdWay != 0f) holdHeight = float.NaN;
			else if (float.IsNaN(holdHeight)) holdHeight = height + velocity.y * 2f;
			var to = holdWay == 0f ? Mathf.Clamp((holdHeight - height) * 0.1f, -4f, 4f) / speed : holdWay;
			bend = (to - climbs) * 0.5f;
		}
		var least = Mathf.Max(-Steepest, (speed - Never + 15f) * 0.02f - Steepest);
		var most = Mathf.Min(Steepest, (Ceiling - height) * 0.1f / speed);
		if (height < ground + Floor + 400f) least = Mathf.Max(least, (ground + Floor - height) * 0.1f / speed); // she won't be flown into the ground
		if (steep > 0.08f * speed) least = Mathf.Max(least, Mathf.Min(steep * 1.25f / speed, 1.5f * Steepest)); // nor into a mountain she would no longer clear if she waited
		most = Mathf.Max(most, least);
		var saves = climbs + bend * 2f < least;
		bend = Mathf.Clamp(bend, (least - climbs) * 0.5f, Mathf.Max((most - climbs) * 0.5f, -PushDown / speed));
		if (saves) (holdWay, holdHeight) = (float.NaN, float.NaN);

		// the angle to the air that gives this lift, never so much that she stalls
		var needs = Mathf.Clamp((bend * speed + G * Mathf.Cos(climbs)) / Mathf.Max(Mathf.Cos(bank), 0.5f), -0.2f * G, 1.8f * G) * Ship.Mass - thrust * Mathf.Sin(attack);
		var angle = Mathf.Clamp(needs / Mathf.Max(press * Area * whole, 1f), -0.4f, HeldLift) / Slope + NoLift;
		var raise = Mathf.Clamp(bend, -0.05f, 0.05f) + Mathf.Clamp((angle - attack) * 1.2f, -0.1f, 0.1f);

		// ---- bank and pedals
		var roll = Mathf.Abs(inputs.roll) > 0.03f ? inputs.roll * Rolls : Mathf.Abs(bank) < 3f * Mathf.Deg2Rad ? -bank * 0.5f : 0f;
		var limit = MostBank * Mathf.Deg2Rad * Mathf.Clamp01((speed * Mathf.Sqrt(aircraft.airDensity / 1.225f) - 62f) / 15f); // slow, she needs all her lift to stay up
		roll = Mathf.Clamp(roll, (-limit - bank) * 0.6f, (limit - bank) * 0.6f);
		var turn = G * Mathf.Tan(bank) * Mathf.Clamp01(lift * whole * press * Area / Weight) / speed;
		var swings = (slip + inputs.yaw * Slips) * 0.6f; // the pedals hold her nose a little to the side, and she slowly turns that way

		// ---- how she turns about herself: rates seen from herself, nose down, right and left wing down positive, as the game counts
		var flat = new Vector3(right.x, 0f, right.z).normalized;
		var rates = Quaternion.Inverse(turned) * (Vector3.up * turn - flat * raise + up * swings - nose * roll);
		var now = Quaternion.Inverse(turned) * body.angularVelocity;
		var grip = Mathf.Clamp(press / 4800f, 0.3f, 1.5f);
		// A wing that is lost pulls her over, an engine that stands swings her round; the computer trims that away as far as the controls reach.
		var pushed = new Vector3(0f, -swing / Ship.Inertia.y, -lean * lift * press * Area / Ship.Inertia.z);
		var miss = rates - now;
		pushed += Shake();
		Vector3 gains = Vector3.zero, works = Vector3.zero;
		for (var i = 0; i < 3; i++)
		{
			trim[i] = Mathf.Clamp(trim[i] + miss[i] * 0.4f * dt, -controls[i] * grip, controls[i] * grip);
			works[i] = Mathf.Clamp((miss[i] * 1.8f + trim[i]) / (controls[i] * grip), -1f, 1f);
			gains[i] = works[i] * controls[i] * grip + pushed[i];
		}
		Works = works;
		body.linearVelocity = velocity + force * (dt / Ship.Mass);
		body.angularVelocity += turned * gains * dt;
	}

	// N of all her engines at full power.
	private float Pulls(float speed) => Thrust * Mathf.Clamp(1.5f - 0.5f * speed / Top, 0.5f, 1.4f) * Mathf.Pow(aircraft.airDensity / 0.909f, 0.7f);

	// Shot down, in a widening spiral, until the ground or the sea stops her.
	private void Fall(Rigidbody body, float height, float dt)
	{
		if (lost == 0f)
		{
			var right = body.rotation * Vector3.right;
			fallSpeed = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z).magnitude;
			(fallClimb, fallBank) = (body.linearVelocity.y, Mathf.Asin(Mathf.Clamp(-right.y, -1f, 1f)) * Mathf.Rad2Deg);
			fallTurn = body.angularVelocity.y;
		}
		lost += dt;
		var yaw = transform.eulerAngles.y;
		if (height < 15f * Ship.Scale || Physics.Raycast(transform.position + Vector3.up * 300f, Vector3.down, 300f + 35f * Ship.Scale, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore))
		{
			fallSpeed = Mathf.MoveTowards(fallSpeed, 0f, 25f * dt);
			fallClimb = Mathf.MoveTowards(fallClimb, height < 15f * Ship.Scale && height > -80f ? -3f : 0f, 40f * dt);
			fallTurn = Mathf.MoveTowards(fallTurn, 0f, 0.05f * dt);
			fallBank = Mathf.MoveTowards(fallBank, 0f, 5f * dt);
			Go(body, yaw, 0f, dt);
			return;
		}
		fallSpeed = Mathf.MoveTowards(fallSpeed, 90f, 2f * dt);
		fallClimb = Mathf.MoveTowards(fallClimb, -65f, 2.5f * dt);
		fallTurn = Mathf.MoveTowards(fallTurn, (fallTurn < 0f ? -4f : 4f) * Mathf.Deg2Rad, 0.3f * Mathf.Deg2Rad * dt);
		fallBank = Mathf.MoveTowards(fallBank, fallTurn < 0f ? -38f : 38f, 2f * dt);
		Go(body, yaw, Mathf.Min(lost, 25f), dt);
	}

	private void Go(Rigidbody body, float yaw, float pitch, float dt)
	{
		body.linearVelocity = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * fallSpeed + Vector3.up * fallClimb;
		// A step of the turn, and what she still lacks of the slant that goes with it.
		var to = Quaternion.Euler(pitch, yaw + fallTurn * Mathf.Rad2Deg * dt, -fallBank);
		(to * Quaternion.Inverse(body.rotation)).ToAngleAxis(out var angle, out var axis);
		if (angle > 180f) angle -= 360f;
		if (Mathf.Abs(angle) < 0.0001f || float.IsInfinity(axis.x)) { body.angularVelocity = Vector3.up * fallTurn; return; }
		var need = axis * (angle * Mathf.Deg2Rad / dt);
		var tilt = need - Vector3.up * need.y;
		body.angularVelocity = Vector3.up * need.y + Vector3.ClampMagnitude(tilt * 0.1f, 0.15f);
	}
}
