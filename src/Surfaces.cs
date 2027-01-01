using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ArsenalBirdTest;

// Moves her 36 elevons and two rudders. Only looks: Flight.cs flies her without them. They move only for a reason: the stick, or her flight computer that holds her against the wind or rights her.
// Full stick brings them all to the same angle, each in its own time. Other machines see the stick it is sent, and tell from how she rocks what the computer does about it.
internal sealed class Surfaces : MonoBehaviour
{
	internal const float Elevon = 20f, Rudder = 13f; // degrees at most, each way (check/surfaces.py reads these)
	private const float Far = 12000f; // m from the camera, beyond which nobody sees them move

	public Aircraft aircraft;
	public Transform[] hinges;
	public float[] outs; // how far out, -1 port tip to 1 starboard tip; 0 for a rudder

	private Quaternion[] rest;
	private float[] angles, speeds, lags;
	private Vector3 smooth;
	private Flight flight;

	internal static void Build(Aircraft aircraft, Dictionary<string, Transform> objects)
	{
		var all = aircraft.gameObject.AddComponent<Surfaces>();
		var found = objects.Where(o => o.Key.StartsWith("Elevon") || o.Key.StartsWith("Rudder")).Select(o => o.Value).ToArray();
		(all.aircraft, all.hinges) = (aircraft, found);
		all.outs = found.Select(h => h.name.StartsWith("Rudder") ? 0f : aircraft.transform.InverseTransformPoint(h.position).x / (Ship.Span / 2f)).ToArray();
	}

	private void Awake()
	{
		if (hinges == null) return;
		flight = GetComponent<Flight>();
		rest = hinges.Select(h => h.localRotation).ToArray();
		(angles, speeds, lags) = (new float[hinges.Length], new float[hinges.Length], new float[hinges.Length]);
		var luck = new System.Random(7);
		for (var i = 0; i < hinges.Length; i++) lags[i] = Mathf.Lerp(0.15f, 0.7f, (float)luck.NextDouble());
	}

	private void Update()
	{
		var dt = Time.deltaTime;
		var from = Camera.main;
		if (dt <= 0f || rest == null || !aircraft.networked || aircraft.disabled || aircraft.rb == null || from == null) return;
		if ((from.transform.position - transform.position).sqrMagnitude > Far * Far) return;
		var inputs = aircraft.GetInputs();
		var turns = Quaternion.Inverse(transform.rotation) * aircraft.rb.angularVelocity;
		smooth = Vector3.Lerp(smooth, turns, dt * 0.5f);
		var works = aircraft.LocalSim ? flight.Works : (smooth - turns) * 25f;
		float pitch = Wish(-inputs.pitch, -works.x), roll = Wish(inputs.roll, -works.z), yaw = Wish(inputs.yaw, works.y);
		for (var i = 0; i < hinges.Length; i++)
		{
			if (hinges[i] == null || hinges[i].root != transform.root) continue; // shot off with its wing
			float most = outs[i] == 0f ? Rudder : Elevon, to = most * (outs[i] == 0f ? -yaw : pitch + roll * Mathf.Sign(outs[i]));
			angles[i] = Mathf.Clamp(Mathf.SmoothDamp(angles[i], Mathf.Clamp(to, -most, most), ref speeds[i], lags[i], 40f, dt), -most, most);
			hinges[i].localRotation = rest[i] * Quaternion.Euler(angles[i], 0f, 0f);
		}
	}

	// Up to 1 each way: the stick, and as far as that is let go what the computer does.
	private static float Wish(float stick, float computer) => Mathf.Lerp(Mathf.Clamp(computer * 0.8f, -0.8f, 0.8f), Mathf.Sign(stick), Mathf.Abs(stick));
}
