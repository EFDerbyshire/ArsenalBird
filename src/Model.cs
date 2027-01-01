using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ArsenalBirdTest;

// Her own shapes and paint, from art/ (see art/build.py and art/paint.py). Coordinates: metres, y = 0 at the wing's middle, nose along +z, starboard +x.
internal sealed class Model
{
	internal sealed class Node
	{
		public string Name, Section; // the part of the ship it breaks off with, empty for what hangs on another node
		public Node Parent;
		public Vector3 Position;
		public Quaternion Rotation;
		public Sub[] Subs;
	}

	internal struct Sub
	{
		public Material Material;
		public string Paint;
		public Vector3[] Vertices, Normals;
		public Vector2[] Uv;
		public int[] Triangles;
	}

	public readonly List<Node> Nodes = new();
	public readonly Dictionary<string, Transform> Objects = new();

	private static Shader lit;
	private static Shader Lit => lit ??= Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(s => s.name == "Universal Render Pipeline/Lit")
		?? Shader.Find("Universal Render Pipeline/Lit") ?? throw new MissingReferenceException("The game's Lit shader is not loaded");

	public Model()
	{
		using var stream = new BinaryReader(new GZipStream(Resource("model.bin"), CompressionMode.Decompress));
		var bytes = new MemoryStream();
		stream.BaseStream.CopyTo(bytes);
		bytes.Position = 0;
		using var data = new BinaryReader(bytes);

		var materials = new (string Name, Material Material)[data.ReadInt32()];
		for (var i = 0; i < materials.Length; i++) materials[i] = Paint(data);

		var count = data.ReadInt32();
		for (var i = 0; i < count; i++)
		{
			var node = new Node { Name = Text(data), Section = Text(data) };
			var parent = data.ReadInt32();
			if (parent >= 0) node.Parent = Nodes[parent];
			node.Position = Vector(data);
			node.Rotation = new Quaternion(data.ReadSingle(), data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
			node.Subs = new Sub[data.ReadInt32()];
			for (var s = 0; s < node.Subs.Length; s++)
			{
				var (name, material) = materials[data.ReadInt32()];
				int vertices = data.ReadInt32(), indices = data.ReadInt32();
				node.Subs[s] = new Sub
				{
					Material = material,
					Paint = name,
					Vertices = Many(vertices, () => Vector(data)),
					Normals = Many(vertices, () => Vector(data)),
					Uv = Many(vertices, () => new Vector2(data.ReadSingle(), data.ReadSingle())),
					Triangles = Many(indices, data.ReadInt32)
				};
			}
			Nodes.Add(node);
		}
	}

	private static T[] Many<T>(int count, Func<T> read)
	{
		var result = new T[count];
		for (var i = 0; i < count; i++) result[i] = read();
		return result;
	}

	private static Vector3 Vector(BinaryReader data) => new(data.ReadSingle(), data.ReadSingle(), data.ReadSingle());

	private static string Text(BinaryReader data) => System.Text.Encoding.UTF8.GetString(data.ReadBytes(data.ReadInt32()));

	private static Stream Resource(string name) => typeof(Model).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);

	private static (string, Material) Paint(BinaryReader data)
	{
		string name = Text(data), image = Text(data);
		var color = new Color(data.ReadSingle(), data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
		float metallic = data.ReadSingle(), smoothness = data.ReadSingle();
		var paint = Keep(new Material(Lit), Prefix + name);
		paint.SetColor("_BaseColor", color.gamma);
		paint.SetFloat("_Metallic", metallic);
		paint.SetFloat("_Smoothness", smoothness);
		if (image is "" or "glow") return (name, paint); // Lamps.cs lights the glowing ones
		paint.SetTexture("_BaseMap", Painted(image + "-paint.jpg", false));
		// These two together, because the game holds that variant of its shader.
		paint.SetTexture("_BumpMap", Painted(image + "-relief.png", true));
		paint.SetTexture("_MetallicGlossMap", Painted(image + "-shine.png", true)); // red: metal, alpha: shine
		paint.SetFloat("_BumpScale", 1f);
		paint.SetFloat("_Smoothness", 1f);
		paint.EnableKeyword("_NORMALMAP");
		paint.EnableKeyword("_METALLICSPECGLOSSMAP");
		return (name, paint);
	}

	internal const string Prefix = "Arsenal bird ";

	// Linear: it holds numbers, not colours.
	private static Texture2D Painted(string file, bool linear)
	{
		using var memory = new MemoryStream();
		using (var from = Resource(file)) from.CopyTo(memory);
		var picture = Keep(new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 }, Prefix + file);
		picture.LoadImage(memory.ToArray());
		picture.Compress(false);
		picture.Apply(false, true);
		return picture;
	}

	private static Texture2D Load(string file)
	{
		using var memory = new MemoryStream();
		using (var from = Resource(file)) from.CopyTo(memory);
		var picture = Keep(new Texture2D(2, 2, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 }, Prefix + file);
		picture.LoadImage(memory.ToArray());
		return picture;
	}

	public static Texture2D Picture(string image) => Load(image + ".png");

	public static Sprite Icon(string file)
	{
		var picture = Load(file);
		return Keep(Sprite.Create(picture, new Rect(0f, 0f, picture.width, picture.height), new Vector2(0.5f, 0.5f), 100f), Prefix + file);
	}

	// Figures worked out by the scripts in check/: lines of name;number;number...
	public static Dictionary<string, string[]> Table(string file)
	{
		using var lines = new StreamReader(Resource(file));
		return lines.ReadToEnd().Split('\n').Select(l => l.Trim()).Where(l => l != "" && l[0] != '#').Select(l => l.Split(';')).ToDictionary(l => l[0], l => l.Skip(1).ToArray());
	}

	public static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

	public static T Keep<T>(T asset, string name) where T : Object
	{
		asset.name = name;
		asset.hideFlags = HideFlags.DontUnloadUnusedAsset;
		return asset;
	}

	public Node Find(string name) => Nodes.First(n => n.Name == name);

	// Makes objects for everything under a node, or for the whole ship, except what skip names.
	public void Place(Transform under, Node parent, int layer, Func<Node, bool> skip)
	{
		foreach (var node in Nodes)
		{
			if (node.Parent != parent || skip(node)) continue;
			var place = Child(under, node.Name, node.Position, layer);
			place.localRotation = node.Rotation;
			Dress(place.gameObject, node);
			Objects[node.Name] = place;
			Place(place, node, layer, skip);
		}
	}

	public static Transform Child(Transform under, string name, Vector3 position, int layer)
	{
		var child = new GameObject(name) { layer = layer }.transform;
		child.SetParent(under, false);
		child.localPosition = position;
		return child;
	}

	// Gives an object the node's shape, in place of the one it may have.
	public void Dress(GameObject on, Node node)
	{
		var subs = node.Subs;
		if (subs.Length == 0) return;
		var mesh = Keep(new Mesh { indexFormat = IndexFormat.UInt32, subMeshCount = subs.Length }, Prefix + node.Name);
		mesh.vertices = subs.SelectMany(s => s.Vertices).ToArray();
		mesh.normals = subs.SelectMany(s => s.Normals).ToArray();
		mesh.uv = subs.SelectMany(s => s.Uv).ToArray();
		var first = 0;
		for (var i = 0; i < subs.Length; i++)
		{
			mesh.SetTriangles(subs[i].Triangles, i, false, first);
			first += subs[i].Vertices.Length;
		}
		mesh.RecalculateTangents(); // for the relief
		mesh.RecalculateBounds();
		mesh.UploadMeshData(!node.Name.StartsWith("Hull Outer")); // those bend (Flex.cs)
		(on.TryGetComponent<MeshFilter>(out var filter) ? filter : on.AddComponent<MeshFilter>()).sharedMesh = mesh;
		(on.TryGetComponent<MeshRenderer>(out var renderer) ? renderer : on.AddComponent<MeshRenderer>()).sharedMaterials = subs.Select(s => s.Material).ToArray();
	}

	// The simple shape bullets and hulls hit. Origin: where the object it goes on stands, in the model's coordinates.
	public void Solid(GameObject on, Node node, Vector3 origin, PhysicsMaterial surface)
	{
		var mesh = Keep(new Mesh(), Prefix + node.Name);
		mesh.vertices = node.Subs.SelectMany(s => s.Vertices).Select(v => v + node.Position - origin).ToArray();
		mesh.triangles = node.Subs.SelectMany((s, i) =>
		{
			var first = node.Subs.Take(i).Sum(o => o.Vertices.Length);
			return s.Triangles.Select(t => t + first);
		}).ToArray();
		mesh.RecalculateBounds();
		var shape = on.AddComponent<MeshCollider>();
		shape.convex = true;
		shape.sharedMesh = mesh;
		shape.sharedMaterial = surface;
	}
}
