using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace ArsenalBirdTest;

// A drone's number on its fins and nose, the one it has in the drone panel. Goes on the real drones and on those that are only looks (Puppet.cs).
// Adapted from the C-75 Mothership mod, Markings.cs and Pylon.cs: Copyright (c) 2026 0reo1, MIT License (LICENSE-C-75-Mothership.txt).
internal sealed class Markings : MonoBehaviour
{
	private const int Across = 8, Down = 10; // numbers in the picture, art/stencils.py
	private const string Skin = "UCAV1_skin";
	private static readonly Color Paint = new(0.74f, 0.75f, 0.73f, 0.8f);
	private static readonly int BaseColour = Shader.PropertyToID("_BaseColor"), HitPoints = Shader.PropertyToID("_HitPoints");

	private static Stencil[] stencils;
	private static Material paint;
	private static bool failed;
	private static readonly Dictionary<(Stencil, int), Mesh> cut = new();
	private static MaterialPropertyBlock block;

	private readonly List<(MeshRenderer Under, Stencil Place, MeshFilter Shape, MeshRenderer Mark)> marks = new();
	private float next;

	public int Number { get; private set; }

	/// <summary>Paints this number on the drone, over the one it may have.</summary>
	public static void Put(Component drone, int number)
	{
		if (failed || GameManager.IsHeadless) return;
		try
		{
			if (stencils == null) Prepare();
			if (!drone.TryGetComponent<Markings>(out var its))
			{
				its = drone.gameObject.AddComponent<Markings>();
				its.Fit(drone);
			}
			if (its.Number == number) return;
			its.Number = number;
			foreach (var (_, place, shape, _) in its.marks) shape.sharedMesh = Cut(place, number);
			its.Refresh();
		}
		catch (Exception e)
		{
			failed = true;
			Plugin.Log.LogWarning($"No numbers on the drones: {e}");
		}
	}

	/// <summary>The number on this drone, 0 if it has none.</summary>
	public static int Of(Component drone) => drone.TryGetComponent<Markings>(out var its) ? its.Number : 0;

	private static bool Is(Mesh mesh, string part) => mesh != null && (mesh.name == part || mesh.name == part + " Instance");

	private static bool Painted(Renderer renderer) => renderer.sharedMaterials.Any(m => m != null && m.name.StartsWith(Skin));

	private void Fit(Component drone)
	{
		var shapes = drone.GetComponentsInChildren<MeshFilter>(true).AsEnumerable();
		if (drone is Aircraft craft) shapes = shapes.Concat(craft.partLookup.Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<MeshFilter>(true))).Distinct();
		foreach (var shape in shapes.ToList())
		{
			if (!shape.TryGetComponent<MeshRenderer>(out var under) || !Painted(under)) continue;
			foreach (var place in stencils.Where(s => s.Points.Count > 0 && Is(shape.sharedMesh, s.Part)))
			{
				var on = Model.Child(shape.transform, "Drone number", Vector3.zero, shape.gameObject.layer).gameObject;
				var its = on.AddComponent<MeshFilter>();
				var mark = on.AddComponent<MeshRenderer>();
				(mark.shadowCastingMode, mark.sharedMaterial, mark.renderingLayerMask) = (ShadowCastingMode.Off, paint, under.renderingLayerMask);
				marks.Add((under, place, its, mark));
			}
		}
	}

	private void Update()
	{
		if (Time.unscaledTime < next) return;
		next = Time.unscaledTime + 0.3f;
		Refresh();
	}

	// Shown while the skin under it is and while it is large enough to be seen, and burnt away with that skin.
	private void Refresh()
	{
		var camera = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : null;
		foreach (var (under, place, _, mark) in marks)
		{
			if (under == null || mark == null) continue;
			mark.enabled = under.enabled && (camera == null || place.Size * camera.pixelHeight > 0.8f * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * Vector3.Distance(camera.transform.position, under.transform.position));
			if (!mark.enabled) continue;
			var left = 100f;
			if (under.HasPropertyBlock())
			{
				under.GetPropertyBlock(block);
				if (block.HasFloat(HitPoints)) left = block.GetFloat(HitPoints);
			}
			else if (under.sharedMaterials.FirstOrDefault(m => m != null && m.name.StartsWith(Skin)) is { } skin && skin.HasProperty(HitPoints)) left = skin.GetFloat(HitPoints);
			if (left > 97f)
			{
				if (mark.HasPropertyBlock()) mark.SetPropertyBlock(null);
				continue;
			}
			var burnt = Paint;
			burnt.a *= Mathf.Lerp(0.15f, 1f, left / 100f);
			block.Clear();
			block.SetColor(BaseColour, burnt);
			mark.SetPropertyBlock(block);
		}
	}

	// ---- once

	private static void Prepare()
	{
		stencils = Stencil.All();
		block = new MaterialPropertyBlock();
		paint = Clear("Carrier drone numbers", Model.Picture("numbers"));
		foreach (var colour in new[] { "_BaseColor", "_Color" }) if (paint.HasProperty(colour)) paint.SetColor(colour, Paint);

		var prefabs = Arsenal.Shapes.Select(d => d.unitPrefab.transform).ToArray();
		foreach (var part in stencils.GroupBy(s => s.Part))
		{
			var skin = prefabs.SelectMany(p => p.GetComponentsInChildren<MeshFilter>(true)).FirstOrDefault(f => Is(f.sharedMesh, part.Key) && f.TryGetComponent<MeshRenderer>(out var r) && Painted(r));
			if (skin == null)
			{
				if (prefabs.Length > 1 || part.Key.StartsWith("UCAV1")) Plugin.Log.LogWarning($"No drone has a {part.Key} for its number");
				continue;
			}
			var (points, normals, triangles) = Read(skin.sharedMesh, Array.FindIndex(skin.GetComponent<MeshRenderer>().sharedMaterials, m => m != null && m.name.StartsWith(Skin)));
			foreach (var place in part) place.Cut(points, normals, triangles, prefabs.First(p => skin.transform.IsChildOf(p)).worldToLocalMatrix * skin.transform.localToWorldMatrix);
		}
		Plugin.Log.LogInfo($"Drone numbers, drawn with {paint.shader.name}: {string.Join(", ", stencils.Select(s => $"{s.Part} {s.Points.Count / 3}"))} triangles");
	}

	/// <summary>A see-through material with this picture on it.</summary>
	internal static Material Clear(string name, Texture2D picture)
	{
		// Lit, see-through, fogged and clouded like everything else: the Mercator's fan is drawn that way.
		var from = Resources.FindObjectsOfTypeAll<Material>().Where(m => m.HasProperty("_BaseMap") && m.HasProperty(BaseColour) && m.shader.name.EndsWith("/Lit") && !m.shader.name.Contains("Particles")
				&& m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") && !new[] { "_EMISSION", "_NORMALMAP", "_ALPHAPREMULTIPLY_ON", "_METALLICSPECGLOSSMAP" }.Any(m.IsKeywordEnabled))
			.OrderBy(m => m.name == "cargoJet1_fan_fast" ? 0 : m.shader.name.StartsWith("CloudAware") ? 1 : 2).FirstOrDefault() ?? throw new InvalidOperationException("the game has no material for them");
		var paint = Model.Keep(new Material(from), name);
		foreach (var map in new[] { "_BaseMap", "_MainTex" })
		{
			if (!paint.HasProperty(map)) continue;
			paint.SetTexture(map, picture);
			paint.SetTextureScale(map, Vector2.one);
			paint.SetTextureOffset(map, Vector2.zero);
		}
		if (paint.HasProperty("_OcclusionMap")) paint.SetTexture("_OcclusionMap", Texture2D.whiteTexture);
		foreach (var (figure, value) in new[] { ("_Metallic", 0f), ("_Smoothness", 0.35f), ("_Glossiness", 0.35f) }) if (paint.HasProperty(figure)) paint.SetFloat(figure, value);
		return paint;
	}

	private static Mesh Cut(Stencil place, int number)
	{
		if (number is < 1 or > Across * Down) return null;
		if (cut.TryGetValue((place, number), out var had) && had != null) return had;
		int column = (number - 1) % Across, row = Down - 1 - (number - 1) / Across;
		var mesh = Model.Keep(new Mesh(), $"Drone number {number}");
		mesh.SetVertices(place.Points);
		mesh.SetNormals(place.Normals);
		mesh.SetUVs(0, place.On.Select(o => new Vector2((column + o.x) / Across, (row + o.y) / Down)).ToList());
		mesh.SetTriangles(Enumerable.Range(0, place.Points.Count).ToArray(), 0);
		mesh.RecalculateBounds();
		mesh.UploadMeshData(true);
		return cut[(place, number)] = mesh;
	}

	// The game keeps its meshes on the graphics card only, so they are read back from there.
	private static (Vector3[] Points, Vector3[] Normals, int[] Triangles) Read(Mesh mesh, int sub)
	{
		if (mesh.isReadable) return (mesh.vertices, mesh.normals, mesh.GetTriangles(sub));
		Vector3[] All(VertexAttribute what)
		{
			var format = mesh.GetVertexAttributeFormat(what);
			if (!mesh.HasVertexAttribute(what) || format is not (VertexAttributeFormat.Float32 or VertexAttributeFormat.Float16 or VertexAttributeFormat.SNorm8 or VertexAttributeFormat.SNorm16))
				throw new NotSupportedException($"{mesh.name}: {what} is {format}");
			using var buffer = mesh.GetVertexBuffer(mesh.GetVertexAttributeStream(what));
			var bytes = new byte[buffer.count * buffer.stride];
			buffer.GetData(bytes);
			int offset = mesh.GetVertexAttributeOffset(what), stride = buffer.stride;
			float Figure(int i, int k) => format switch
			{
				VertexAttributeFormat.Float32 => BitConverter.ToSingle(bytes, i * stride + offset + k * 4),
				VertexAttributeFormat.Float16 => Mathf.HalfToFloat(BitConverter.ToUInt16(bytes, i * stride + offset + k * 2)),
				VertexAttributeFormat.SNorm16 => BitConverter.ToInt16(bytes, i * stride + offset + k * 2) / 32767f,
				_ => (sbyte)bytes[i * stride + offset + k] / 127f
			};
			return Enumerable.Range(0, mesh.vertexCount).Select(i => new Vector3(Figure(i, 0), Figure(i, 1), Figure(i, 2))).ToArray();
		}
		using var indices = mesh.GetIndexBuffer();
		var raw = new byte[indices.count * indices.stride];
		indices.GetData(raw);
		var part = mesh.GetSubMesh(sub);
		var triangles = Enumerable.Range(part.indexStart, part.indexCount).Select(i => part.baseVertex + (indices.stride == 2 ? BitConverter.ToUInt16(raw, i * 2) : BitConverter.ToInt32(raw, i * 4))).ToArray();
		return (All(VertexAttribute.Position), All(VertexAttribute.Normal), triangles);
	}
}
