using System;
using System.Collections.Generic;
using UnityEngine;

namespace ArsenalBirdTest;

// Where a number goes on a drone, and the piece of its skin that lies there. No game needed, so check/marks can try it on the real shape.
// How it is cut out of the skin is adapted from the C-75 Mothership mod, Markings.cs: Copyright (c) 2026 0reo1, MIT License (LICENSE-C-75-Mothership.txt).
internal sealed class Stencil
{
	private const float Above = 0.0025f; // m over the skin

	public string Part; // the mesh it lies on
	public Vector3 At, Up, Face; // in metres from the drone's origin; which way is up in the number; which way the skin faces there
	public float Size;

	// In the part's own space, three corners after another; On: where each is in the number's square, 0 to 1.
	public readonly List<Vector3> Points = new(), Normals = new();
	public readonly List<Vector2> On = new();

	// On the Hammerhead the outer sides of both fins; the nose ahead of the intake; and under it. On the nose the top of the number is towards the tail. Under the nose it lies just ahead of the wheel's doors.
	public static Stencil[] All() => new[]
	{
		new Stencil { Part = "UCAV1_vstab_L", At = new Vector3(-0.64f, 0.43f, -2.74f), Up = Vector3.up, Face = new Vector3(-0.8f, -0.6f, 0f), Size = 0.42f },
		new Stencil { Part = "UCAV1_vstab_R", At = new Vector3(0.64f, 0.43f, -2.74f), Up = Vector3.up, Face = new Vector3(0.8f, -0.6f, 0f), Size = 0.42f },
		new Stencil { Part = "UCAV1_nose", At = new Vector3(0f, 0.12f, 2.64f), Up = Vector3.back, Face = Vector3.up, Size = 0.6f },
		new Stencil { Part = "UCAV1_nose", At = new Vector3(0f, -0.45f, 3.38f), Up = Vector3.back, Face = Vector3.down, Size = 0.5f },
		// The Mako: both sides of its one fin, its back behind the radome, and its belly ahead of the intake.
		new Stencil { Part = "Mako_Tail", At = new Vector3(-0.022f, 0.98f, -2.55f), Up = Vector3.up, Face = Vector3.left, Size = 0.42f },
		new Stencil { Part = "Mako_Tail", At = new Vector3(0.022f, 0.98f, -2.55f), Up = Vector3.up, Face = Vector3.right, Size = 0.42f },
		new Stencil { Part = "Mako_Nose", At = new Vector3(0f, 0.25f, 2.85f), Up = Vector3.back, Face = Vector3.up, Size = 0.42f },
		new Stencil { Part = "Mako_Body", At = new Vector3(0f, -0.36f, 2.2f), Up = Vector3.back, Face = Vector3.down, Size = 0.45f },
		// The Barracuda: the outer sides of both fins, and its back ahead of the intake. The Skate: its back behind the intake.
		new Stencil { Part = "Barracuda_Tail", At = new Vector3(-0.874f, 0.807f, -3.36f), Up = Vector3.up, Face = new Vector3(-0.788f, -0.616f, 0f), Size = 0.32f },
		new Stencil { Part = "Barracuda_Tail", At = new Vector3(0.874f, 0.807f, -3.36f), Up = Vector3.up, Face = new Vector3(0.788f, -0.616f, 0f), Size = 0.32f },
		new Stencil { Part = "Barracuda_Body", At = new Vector3(0f, 0.58f, 1.72f), Up = Vector3.back, Face = Vector3.up, Size = 0.34f },
		new Stencil { Part = "Skate_Body", At = new Vector3(0f, 0.54f, 0.93f), Up = Vector3.back, Face = Vector3.up, Size = 0.3f }
	};

	private struct Corner { public Vector3 P, N; public Vector2 On; }

	/// <summary>The skin's triangles under the square, cut off at its edges. to: from the part's space to the drone's.</summary>
	public void Cut(Vector3[] points, Vector3[] normals, int[] triangles, Matrix4x4 to)
	{
		var up = Vector3.ProjectOnPlane(Up, Face).normalized;
		var right = Vector3.Cross(up, -Face.normalized); // for somebody who looks at it
		var poly = new List<Corner>();
		for (var t = 0; t + 2 < triangles.Length; t += 3)
		{
			poly.Clear();
			Vector3 a = to.MultiplyPoint3x4(points[triangles[t]]), b = to.MultiplyPoint3x4(points[triangles[t + 1]]), c = to.MultiplyPoint3x4(points[triangles[t + 2]]);
			if (Vector3.Dot(Vector3.Cross(b - a, c - a).normalized, Face.normalized) < 0.5f) continue;
			for (var k = 0; k < 3; k++)
			{
				var i = triangles[t + k];
				var v = to.MultiplyPoint3x4(points[i]) - At;
				if (Mathf.Abs(Vector3.Dot(v, Face.normalized)) > 0.2f) { poly.Clear(); break; } // the other side of the nose, whose inner face looks this way
				poly.Add(new Corner { P = points[i], N = normals[i], On = new Vector2(Vector3.Dot(v, right) / Size + 0.5f, Vector3.Dot(v, up) / Size + 0.5f) });
			}
			for (var edge = 0; edge < 4 && poly.Count > 0; edge++) poly = Trim(poly, edge);
			for (var k = 1; k + 1 < poly.Count; k++)
				foreach (var i in new[] { 0, k, k + 1 })
				{
					Points.Add(poly[i].P + poly[i].N.normalized * Above);
					Normals.Add(poly[i].N.normalized);
					On.Add(poly[i].On);
				}
		}
	}

	private static List<Corner> Trim(List<Corner> poly, int edge)
	{
		float Inside(Corner c) => edge switch { 0 => c.On.x, 1 => 1f - c.On.x, 2 => c.On.y, _ => 1f - c.On.y };
		var left = new List<Corner>();
		for (var i = 0; i < poly.Count; i++)
		{
			Corner a = poly[i], b = poly[(i + 1) % poly.Count];
			float x = Inside(a), y = Inside(b);
			if (x >= 0f) left.Add(a);
			if (x >= 0f == y >= 0f) continue;
			var s = x / (x - y);
			left.Add(new Corner { P = Vector3.Lerp(a.P, b.P, s), N = Vector3.Lerp(a.N, b.N, s), On = Vector2.Lerp(a.On, b.On, s) });
		}
		return left;
	}
}
