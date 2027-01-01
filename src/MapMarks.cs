// The drones on the open map: a name beside each, a line to where it is going, and the circle in which it hunts or holds. A click on one picks it.
// Adapted from the C-75 Mothership mod, MapOrders.cs: Copyright (c) 2026 0reo1, MIT License (LICENSE-C-75-Mothership.txt).
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace ArsenalBirdTest;

internal sealed partial class Carrier
{
	private MapMarks marks;

	private void LateUpdate() => (marks ??= new MapMarks(this)).Draw();
}

internal sealed class MapMarks
{
	private const float Lines = 13f; // height of a name on the screen

	private readonly Carrier carrier;
	private readonly List<TextMeshProUGUI> names = new();
	private Shape drawing;
	private float next;

	public MapMarks(Carrier carrier) => this.carrier = carrier;

	/// <summary>The ship is gone, and nobody draws them any more.</summary>
	public void Clear()
	{
		if (drawing != null) Object.Destroy(drawing.gameObject);
	}

	public void Draw()
	{
		var map = SceneSingleton<DynamicMap>.i;
		var shown = map != null && DynamicMap.mapMaximized && !carrier.ship.disabled && carrier.Linked && GameManager.GetLocalAircraft(out var mine) && mine == carrier.ship;
		if (!shown)
		{
			if (drawing != null && drawing.gameObject.activeSelf) drawing.gameObject.SetActive(false);
			return;
		}
		if (drawing == null) Lay(map);
		if (drawing.gameObject.activeSelf && Time.unscaledTime < next) return;
		next = Time.unscaledTime + (DronePanel.Asks == Order.Free ? 0.08f : 0f);
		drawing.gameObject.SetActive(true);

		float scale = map.mapDisplayFactor, small = 1f / Mathf.Max(0.01f, map.mapImage.transform.localScale.x);
		Vector2 On(GlobalPosition at) => new Vector2(at.x, at.z) * scale;
		drawing.Wipe();
		drawing.Soft = 0.7f * small;
		var green = new Color(0.55f, 1f, 0.6f, 0.95f);
		var used = 0;
		var places = new List<Vector2>();
		void Name(Vector2 at, string text, Color colour)
		{
			// Those of a flock go one under the other.
			for (var tries = 0; tries < 12 && places.Any(p => Mathf.Abs(p.x - at.x) < 80f * small && Mathf.Abs(p.y - at.y) < Lines * small); tries++)
				at.y = places.Where(p => Mathf.Abs(p.x - at.x) < 80f * small && Mathf.Abs(p.y - at.y) < Lines * small).Min(p => p.y) - Lines * small;
			places.Add(at);
			if (used == names.Count) names.Add(Label());
			var name = names[used++];
			if (!name.gameObject.activeSelf) name.gameObject.SetActive(true);
			(name.text, name.color, name.rectTransform.localPosition, name.rectTransform.localScale) = (text, colour, at, Vector3.one * small);
		}

		var asks = DronePanel.Asks;
		GlobalPosition cursor = default;
		var choosing = asks != Order.Free && map.TryGetCursorCoordinates(out cursor);
		var circles = new List<(GlobalPosition At, float Radius)>();
		foreach (var drone in carrier.Flying.OrderBy(d => d.Number))
		{
			if (drone.Craft == null) continue;
			var picked = carrier.Picked.Contains(drone.Number);
			var colour = picked ? Color.white : green;
			var at = On(drone.Craft.GlobalPosition());
			if (picked) drawing.Ring(at, 13f * small, 1.6f * small, Color.white);
			if (choosing && picked) drawing.Line(at, On(cursor), 1.2f * small, new Color(1f, 1f, 1f, 0.6f), 4f * small);
			var report = drone.Report;
			var home = drone.Home || report.Does == Does.Returns;
			var faint = new Color(colour.r, colour.g, colour.b, 0.5f);
			if (home) drawing.Line(at, On(carrier.ship.GlobalPosition()), 1.2f * small, new Color(colour.r, colour.g, colour.b, 0.25f), 6f * small);
			else if (report is { Does: Does.Attacks, Prey: { disabled: false } target } && carrier.ship.NetworkHQ.TryGetKnownPosition(target, out var known)) drawing.Line(at, On(known), 1.4f * small, faint);
			else if (drone.Duty.Charge is { } charge) drawing.Line(at, On(charge.GlobalPosition()), 1.4f * small, faint);
			else if (drone.Duty.Placed) drawing.Line(at, On(drone.Duty.Point), 1.4f * small, faint);
			if (!home && drone.Duty.Placed)
			{
				var circle = (drone.Duty.Point, Radius(drone.Duty.Order));
				if (!circles.Contains(circle))
				{
					circles.Add(circle);
					drawing.Ring(On(drone.Duty.Point), circle.Item2 * scale, 1.5f * small, faint);
				}
			}
			Name(at + new Vector2(picked ? 17f : 11f, 0f) * small, $"{drone.Number} {(home ? "HOME" : drone.Duty.Order switch { Order.Attack => "ATTACK", Order.Escort => "ESCORT", Order.Hold => "HOLD", _ => "HUNT" })}", colour);
		}
		if (choosing && asks == Order.Escort)
		{
			var friend = Friend();
			var on = friend != null ? On(friend.GlobalPosition()) : On(cursor);
			if (friend != null) drawing.Ring(on, 16f * small, 1.8f * small, Color.white, dashed: true);
			Name(on + new Vector2(friend != null ? 20f : 12f, 14f) * small, friend == null ? "ESCORT WHOM?" : $"ESCORT {(friend == carrier.ship ? "THE SHIP" : friend is Aircraft craft && Carrier.Of(craft) is { } its && its.Carrier == carrier ? $"DRONE {its.Number}" : friend.unitName)}", Color.white);
		}
		else if (choosing)
		{
			drawing.Ring(On(cursor), Radius(asks) * scale, 1.8f * small, Color.white, dashed: true);
			Name(On(cursor) + new Vector2(12f, 14f) * small, $"{string.Join(", ", carrier.Picked)} {(asks == Order.Hunt ? "HUNT" : "HOLD")} HERE", Color.white);
		}
		for (var i = used; i < names.Count; i++)
			if (names[i].gameObject.activeSelf) names[i].gameObject.SetActive(false);
	}

	/// <summary>Whoever of our side is under the cursor, or nearest to it.</summary>
	internal static Unit Friend()
	{
		var map = SceneSingleton<DynamicMap>.i;
		if (!GameManager.GetLocalHQ(out var ours)) return null;
		Unit found = null;
		var near = 24f * Mathf.Max(1f, Screen.height / 1080f); // pixels
		foreach (var icon in map.mapIcons)
		{
			if (icon is not UnitMapIcon { unit: { disabled: false } unit } || !icon.gameObject.activeSelf || unit.NetworkHQ != ours || unit is Missile or Building or PilotDismounted) continue;
			var far = ((Vector2)(icon.transform.position - Input.mousePosition)).magnitude;
			if (far < near) (found, near) = (unit, far);
		}
		return found;
	}

	private static float Radius(Order order) => order == Order.Hunt ? Duty.Area : Circling.Radius;

	private void Lay(DynamicMap map)
	{
		var made = new GameObject("Carrier drones", typeof(RectTransform)) { layer = map.iconLayer.layer };
		made.transform.SetParent(map.iconLayer.transform, false);
		drawing = made.AddComponent<Shape>();
		drawing.raycastTarget = false;
		drawing.rectTransform.sizeDelta = Vector2.one * 4000f;
		names.Clear();
	}

	private TextMeshProUGUI Label()
	{
		var font = Resources.FindObjectsOfTypeAll<VirtualMFD>().Where(d => d.leftButtons is { Count: > 0 }).Select(d => d.leftButtons[0].GetComponentInChildren<TextMeshProUGUI>(true).font).First();
		var name = DronePanel.Text(drawing.transform, font, 13f, 0f, 0f, 160f, 18f, TextAlignmentOptions.Left, Color.white);
		(name.rectTransform.anchorMin, name.rectTransform.anchorMax, name.rectTransform.pivot) = (Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(0f, 0.5f));
		return name;
	}
}

// A click on one of the ship's drones picks it instead of making it a target; and while the captain is choosing a place, a click on whatever lies there means the place.
[HarmonyPatch(typeof(UnitMapIcon), nameof(UnitMapIcon.ClickIcon))]
internal static class MapClickPatch
{
	private static bool Prefix(UnitMapIcon __instance)
	{
		if (!DynamicMap.mapMaximized) return true;
		if (DronePanel.TakesClicks) return false;
		if (__instance.unit is not Aircraft craft || Carrier.Of(craft) is not { } drone || !drone.Carrier.Linked || !GameManager.GetLocalAircraft(out var mine) || mine != drone.Carrier.ship) return true;
		drone.Carrier.Pick(drone.Number);
		return false;
	}
}

// The same with a gamepad, whose button takes what is nearest to the cursor.
[HarmonyPatch(typeof(DynamicMap), nameof(DynamicMap.SelectFromMap))]
internal static class MapButtonPatch
{
	private static bool Prefix()
	{
		if (!DronePanel.TakesClicks) return true;
		DronePanel.Answer();
		return false;
	}
}
