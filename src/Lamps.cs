using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ArsenalBirdTest;

// Gives everything that glows on her the paint of the game's own aircraft lights. Only once she is there: before that the game may not have loaded it.
internal sealed class Lamps : MonoBehaviour
{
	private static readonly Dictionary<string, Color> glows = new()
	{
		[Model.Prefix + "Lamp red"] = new Color(1f, 0.03f, 0.012f) * 8f, [Model.Prefix + "Lamp green"] = new Color(0.04f, 1f, 0.12f) * 8f,
		[Model.Prefix + "Lamp white"] = new Color(1f, 0.9f, 0.7f) * 8f, [Model.Prefix + "Bay light"] = new Color(1f, 0.62f, 0.3f) * 5f
	};
	private static readonly Dictionary<string, Material> lit = new();

	private void Start()
	{
		foreach (var renderer in GetComponentsInChildren<Renderer>(true))
			if (renderer.sharedMaterials.Any(m => m != null && glows.ContainsKey(m.name)))
				renderer.sharedMaterials = renderer.sharedMaterials.Select(m => m != null && glows.ContainsKey(m.name) ? Lit(m) : m).ToArray();
	}

	private static Material Lit(Material plain)
	{
		if (lit.TryGetValue(plain.name, out var known) && known != null) return known;
		var theirs = Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m => m.name == "navlight_L" && m.HasProperty("_EmissionMap"));
		if (theirs == null) return plain;
		var paint = lit[plain.name] = Model.Keep(new Material(theirs), plain.name + ", lit");
		paint.SetColor("_EmissionColor", glows[plain.name]);
		return paint;
	}
}
