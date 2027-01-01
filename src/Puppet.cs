using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ArsenalBirdTest;

// A drone that is only looks, for where the real one can't be: in its cell and for the first moments under it.
// How its wings fold about their own hinges is taken from the C-75 Mothership mod, RecoveryArm.cs: Copyright (c) 2026 0reo1, MIT License (LICENSE-C-75-Mothership.txt).
internal sealed class Puppet
{
	private sealed class Wing
	{
		public Vector3 Hinge, Axis;
		public float Folded, Spread;
		public readonly List<(Transform What, Vector3 At, Quaternion Turned)> Parts = new();
	}

	public readonly Transform Root;
	public readonly Fit Fit;
	private readonly List<Wing> wings = new();
	private readonly List<MeshRenderer> shown = new();
	public readonly AircraftDefinition Kind;
	public readonly int Number;

	public Puppet(AircraftDefinition drone, Transform under, int number)
	{
		(Kind, Number) = (drone, number);
		Root = Model.Child(under, "Drone", Vector3.zero, under.gameObject.layer);
		var prefab = drone.unitPrefab.transform;
		var folds = prefab.GetComponentsInChildren<FoldingWing>(true).Where(f => f.part != null && f.anchor != null).Select(f => (f.part.transform,
			new Wing { Hinge = prefab.InverseTransformPoint(f.anchor.position), Axis = prefab.InverseTransformDirection(f.anchor.forward), Folded = f.minAngle, Spread = f.maxAngle })).ToArray();
		wings.AddRange(folds.Select(f => f.Item2));
		foreach (var shows in prefab.GetComponentsInChildren<MeshRenderer>())
		{
			if (!shows.enabled || shows.sharedMaterial == GameAssets.i.LoDMat || !shows.TryGetComponent<MeshFilter>(out var shape)) continue;
			var from = shows.transform;
			var piece = Model.Child(Root, from.name, prefab.InverseTransformPoint(from.position), Root.gameObject.layer);
			piece.localRotation = Quaternion.Inverse(prefab.rotation) * from.rotation;
			piece.localScale = from.lossyScale;
			piece.gameObject.AddComponent<MeshFilter>().sharedMesh = shape.sharedMesh;
			var paint = piece.gameObject.AddComponent<MeshRenderer>();
			paint.sharedMaterials = shows.sharedMaterials;
			paint.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // eighty of them, in the dark under the wing
			foreach (var (part, wing) in folds)
				if (from.IsChildOf(part)) wing.Parts.Add((piece, piece.localPosition, piece.localRotation));
		}
		Fit = Fit.Of(drone);
		Markings.Put(Root, number);
		shown.AddRange(Root.GetComponentsInChildren<MeshRenderer>(true));
	}

	public void Show(bool on)
	{
		if (shown.Count == 0 || shown[0] == null || shown[0].enabled == on) return;
		foreach (var piece in shown) if (piece != null) piece.enabled = on;
	}

	/// <summary>0: wings folded up, 1: spread as it flies.</summary>
	public void Spread(float by)
	{
		foreach (var wing in wings)
		{
			var turn = Quaternion.AngleAxis(Mathf.Lerp(wing.Folded, wing.Spread, by), wing.Axis);
			foreach (var (what, at, turned) in wing.Parts)
			{
				what.localPosition = wing.Hinge + turn * (at - wing.Hinge);
				what.localRotation = turn * turned;
			}
		}
	}

	public void Remove()
	{
		if (Root != null) Object.Destroy(Root.gameObject);
	}
}
