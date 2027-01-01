using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ArsenalBirdTest;

// Bends the outermost stretch of each wing, outside the drones' cells: a little up when she pulls, and the tips shake in rough air. Only looks, each machine for itself: what is hit stays where it is.
// The skin hangs on a row of bones; the elevons, the engine and its propellers each ride on a holder that follows the same curve.
internal sealed class Flex : MonoBehaviour
{
	internal const float Root = 338f, Tip = 549f; // m out; check/modelfile.py has the same sums
	internal const int Bones = 13;
	private const float Most = 6f; // m at the tip
	private const float Loads = 5.5f, Gusts = 0.45f, Lags = 25f; // m for each g more than level, for each m/s of turbulence, for each rad/s2 of roll
	private const float Swings = 3.5f, Dies = 0.18f; // rad/s, share of what would stop it at once
	private const float Far = 12000f; // m from the camera

	public Aircraft aircraft;
	public Transform[] riders; // bones and holders
	public Vector3[] rest; // where they stand in their part when nothing bends
	public Vector2[] middles; // how far out and how high the wing is there, from above the ship's own middle

	private Vector3 smooth, slowWay;
	private readonly float[] bends = new float[2], speeds = new float[2];

	// How high the middle of the wing is, that far out.
	private static float Height(float x) => x < 479f ? Mathf.Lerp(32f, 57f, (x - Root) / (479f - Root)) : Mathf.Lerp(57f, 103f, (x - 479f) / (Tip - 479f));

	internal static void Build(Aircraft aircraft, Model model, Dictionary<string, UnitPart> parts)
	{
		var flex = aircraft.gameObject.AddComponent<Flex>();
		flex.aircraft = aircraft;
		var all = new List<(Transform It, Vector2 Middle)>();
		foreach (var (wing, engine) in new[] { ("Outer starboard", "Engine 8"), ("Outer port", "Engine 7") })
		{
			var side = wing.EndsWith("port") ? -1f : 1f;
			var skin = model.Objects["Hull " + wing];
			var bones = Enumerable.Range(0, Bones).Select(i =>
			{
				var x = Mathf.Lerp(Root, Tip, i / (Bones - 1f));
				var bone = new GameObject("Bone").transform;
				bone.SetParent(parts[wing].transform, false);
				bone.position = aircraft.transform.TransformPoint(new Vector3(side * x, Height(x), 0f));
				all.Add((bone, new Vector2(side * x, Height(x))));
				return bone;
			}).ToArray();
			Skin(skin, bones);
			foreach (var node in model.Nodes.Where(n => n.Section == wing || n.Section == engine))
			{
				if (!model.Objects.TryGetValue(node.Name, out var thing) || thing == skin) continue;
				var x = Mathf.Abs(node.Name == "Hull " + engine ? parts[engine].transform.position.x : thing.position.x);
				var holder = new GameObject(node.Name + ", held").transform;
				holder.SetParent(thing.parent, false);
				holder.position = aircraft.transform.TransformPoint(new Vector3(side * x, Height(x), 0f));
				thing.SetParent(holder, true);
				all.Add((holder, new Vector2(side * x, Height(x))));
			}
		}
		(flex.riders, flex.middles) = (all.Select(a => a.It).ToArray(), all.Select(a => a.Middle).ToArray());
		flex.rest = flex.riders.Select(r => r.localPosition).ToArray();
	}

	// Each point of the skin follows the two bones beside it.
	private static void Skin(Transform skin, Transform[] bones)
	{
		var filter = skin.GetComponent<MeshFilter>();
		var mesh = filter.sharedMesh;
		var materials = skin.GetComponent<MeshRenderer>().sharedMaterials;
		DestroyImmediate(skin.GetComponent<MeshRenderer>());
		DestroyImmediate(filter);
		mesh.boneWeights = mesh.vertices.Select(v =>
		{
			var at = Mathf.Clamp01((Mathf.Abs(v.x) - Root) / (Tip - Root)) * (Bones - 1);
			var first = Mathf.Min((int)at, Bones - 2);
			return new BoneWeight { boneIndex0 = first, weight0 = 1f - (at - first), boneIndex1 = first + 1, weight1 = at - first };
		}).ToArray();
		mesh.bindposes = bones.Select(b => b.worldToLocalMatrix * skin.localToWorldMatrix).ToArray();
		var shown = skin.gameObject.AddComponent<SkinnedMeshRenderer>();
		(shown.sharedMesh, shown.bones, shown.rootBone, shown.sharedMaterials) = (mesh, bones, bones[0], materials);
		var bounds = mesh.bounds;
		bounds.center = bones[0].InverseTransformPoint(skin.TransformPoint(bounds.center));
		bounds.Expand(2f * Most);
		shown.localBounds = bounds;
	}

	private void Update()
	{
		var dt = Mathf.Min(Time.deltaTime, 0.05f);
		var from = Camera.main;
		if (dt <= 0f || riders == null || !aircraft.networked || aircraft.disabled || aircraft.rb == null || from == null) return;
		if ((from.transform.position - transform.position).sqrMagnitude > Far * Far) return;
		// What she does, from how her way and her turning change.
		Vector3 way = aircraft.rb.linearVelocity, turns = Quaternion.Inverse(transform.rotation) * aircraft.rb.angularVelocity;
		if (slowWay == Vector3.zero) (slowWay, smooth) = (way, turns);
		(slowWay, smooth) = (Vector3.Lerp(slowWay, way, dt * 2f), Vector3.Lerp(smooth, turns, dt * 2f));
		var g = Mathf.Clamp(Vector3.Dot((way - slowWay) * 2f + Vector3.up * 9.81f, transform.up) / 9.81f - 1f, -1f, 1f);
		var rolls = Mathf.Clamp((turns.z - smooth.z) * 2f, -0.1f, 0.1f);
		var rough = Flight.Rough();
		for (var i = 0; i < 2; i++)
		{
			var to = Mathf.Clamp(g * Loads - rolls * Lags * (i == 0 ? 1f : -1f), -4f, 4f) + rough * Gusts * Flight.Gust(120.6f + 31.4f * i, 2f);
			speeds[i] += ((to - bends[i]) * Swings * Swings - 2f * Dies * Swings * speeds[i]) * dt;
			bends[i] = Mathf.Clamp(bends[i] + speeds[i] * dt, -Most, Most);
		}
		for (var i = 0; i < riders.Length; i++)
		{
			if (riders[i] == null) continue;
			float side = Mathf.Sign(middles[i].x), out_ = Mathf.Clamp01((Mathf.Abs(middles[i].x) - Root) / (Tip - Root)), bend = bends[side > 0f ? 0 : 1];
			riders[i].localPosition = rest[i] + Vector3.up * (bend * out_ * out_);
			riders[i].localRotation = Quaternion.Euler(0f, 0f, side * Mathf.Atan(2f * bend * out_ / (Tip - Root)) * Mathf.Rad2Deg);
		}
	}
}
