using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArsenalBirdTest;

// Lines and filled outlines in the game's user interface, with soft edges. Fill() takes shapes without dents.
internal class Shape : MaskableGraphic
{
	private readonly List<(Vector2[] Points, Color Colour)> fills = new();
	private readonly List<(Vector2 From, Vector2 To, float Width, Color Colour)> lines = new();
	public float Soft = 0.8f; // width of the edge that fades out

	public void Wipe()
	{
		fills.Clear();
		lines.Clear();
		SetVerticesDirty();
	}

	public void Fill(Vector2[] points, Color colour) => fills.Add((points, colour));

	public void Line(Vector2 from, Vector2 to, float width, Color colour, float dash = 0f)
	{
		var length = (to - from).magnitude;
		if (length < 0.001f) return;
		if (dash <= 0f || length / dash > 400f) { lines.Add((from, to, width, colour)); return; }
		var way = (to - from) / length;
		for (var at = 0f; at < length; at += dash * 1.8f) lines.Add((from + way * at, from + way * Mathf.Min(at + dash, length), width, colour));
	}

	public void Outline(Vector2[] points, float width, Color colour, float dash = 0f)
	{
		for (var i = 0; i < points.Length; i++) Line(points[i], points[(i + 1) % points.Length], width, colour, dash);
	}

	/// <summary>dashed: every other piece of it is left out.</summary>
	public void Ring(Vector2 centre, float radius, float width, Color colour, bool dashed = false)
	{
		var points = Round(centre, radius, 96);
		for (var i = 0; i < points.Length; i++)
			if (!dashed || i % 3 != 2) Line(points[i], points[(i + 1) % points.Length], width, colour);
	}

	public static Vector2[] Round(Vector2 centre, float radius, int corners)
	{
		var points = new Vector2[corners];
		for (var i = 0; i < corners; i++) points[i] = centre + new Vector2(Mathf.Cos(2f * Mathf.PI * i / corners), Mathf.Sin(2f * Mathf.PI * i / corners)) * radius;
		return points;
	}

	/// <summary>The part of a shape below a height.</summary>
	public static Vector2[] Below(Vector2[] points, float height)
	{
		var kept = new List<Vector2>();
		for (var i = 0; i < points.Length; i++)
		{
			var (a, b) = (points[i], points[(i + 1) % points.Length]);
			if (a.y <= height) kept.Add(a);
			if (a.y <= height != b.y <= height) kept.Add(a + (b - a) * ((height - a.y) / (b.y - a.y)));
		}
		return kept.ToArray();
	}

	protected override void OnPopulateMesh(VertexHelper mesh)
	{
		mesh.Clear();
		foreach (var (points, colour) in fills)
		{
			var first = mesh.currentVertCount;
			foreach (var point in points) mesh.AddVert(point, colour, Vector2.zero);
			for (var i = 2; i < points.Length; i++) mesh.AddTriangle(first, first + i - 1, first + i);
		}
		foreach (var (from, to, width, colour) in lines)
		{
			if (mesh.currentVertCount > 64000) break;
			var way = (to - from).normalized;
			var across = new Vector2(-way.y, way.x);
			var (start, end) = (from - way * (width * 0.3f), to + way * (width * 0.3f)); // so that corners close
			var clear = new Color(colour.r, colour.g, colour.b, 0f);
			var first = mesh.currentVertCount;
			foreach (var (off, tint) in new[] { (-width / 2f - Soft, clear), (-width / 2f, colour), (width / 2f, colour), (width / 2f + Soft, clear) })
			{
				mesh.AddVert(start + across * off, tint, Vector2.zero);
				mesh.AddVert(end + across * off, tint, Vector2.zero);
			}
			for (var i = first; i < first + 6; i += 2)
			{
				mesh.AddTriangle(i, i + 1, i + 3);
				mesh.AddTriangle(i, i + 3, i + 2);
			}
		}
	}
}

// Something on the panel that can be pressed.
internal sealed class Key : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
	public Action Pressed;
	public bool Over { get; private set; }

	public void OnPointerClick(PointerEventData eventData)
	{
		if (eventData.button == PointerEventData.InputButton.Left) Pressed?.Invoke();
	}

	public void OnPointerEnter(PointerEventData eventData) => Over = true;

	public void OnPointerExit(PointerEventData eventData) => Over = false;

	private void OnDisable() => Over = false;
}

// One tube on the drawing of the ship: a hexagon, also for the mouse.
internal sealed class Cell : Shape, ICanvasRaycastFilter
{
	public const float Size = 19.6f;

	public bool IsRaycastLocationValid(Vector2 sp, Camera eventCamera) =>
		RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, sp, eventCamera, out var at)
		&& Mathf.Abs(at.y) < Size * 0.866f && Mathf.Abs(at.x) * 0.866f + Mathf.Abs(at.y) * 0.5f < Size * 0.866f;
}
