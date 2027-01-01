using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArsenalBirdTest;

// The drones in groups, on the panel: by what they were told to do, by launcher or by kind. Never by target, there may be too many of those: it stands in the drone's own line.
// A click on a group chooses it, its arrow opens it.
internal sealed partial class DronePanel
{
	private const int Lines = 8;
	private const float LineHigh = 26f, LinesAt = 24f, ListHigh = 23f + Lines * LineHigh + 4f;
	private const string Task = "TASK", Launcher = "LAUNCHER", Type = "TYPE", Returns = "Returning";
	private static readonly string[] groupings = { Task, Launcher, Type }, tasks = { "Attacking ground", "Attacking air", "Hunting", "Escorting", "Holding", Returns };

	private string grouping = Task;
	private readonly HashSet<string> opened = new();
	private int top; // the first line shown
	private TextMeshProUGUI groupText;
	private Shape bar;
	private RectTransform list;
	private readonly List<Row> rows = new();

	private sealed class Group
	{
		public string Name, Key; // Key: what choosing it is, in the words of the keys below the list (Quick)
		public List<int> Drones;
	}

	private sealed class Row
	{
		public Group Group; // null: a drone
		public int Number;
		public RectTransform Root;
		public Image Back, Mark;
		public TextMeshProUGUI Title, Count, Name, Kind, Doing, Far;
		public Shape Gauges;
		public Key Key, Arrow;
	}

	/// <summary>By the order it has, not by what it happens to shoot at.</summary>
	private static string TaskOf(Drone drone) => drone.Home || drone.Craft == null || drone.Report.Does == Does.Returns ? Returns : drone.Duty.Order switch
	{
		Order.Attack => tasks[drone.Duty.Targets.FirstOrDefault(t => t != null) is Aircraft ? 1 : 0],
		Order.Escort => tasks[3],
		Order.Hold => tasks[4],
		Order.Recall => Returns,
		_ => tasks[2]
	};

	private static Unit Target(Drone drone) => drone.Report is { Does: Does.Attacks, Prey: { disabled: false } target } ? target : null;

	/// <summary>In its line under its task: what that is about.</summary>
	private string About(Drone drone)
	{
		if (TaskOf(drone) == Returns)
		{
			var bay = carrier.Bays.FirstOrDefault(b => b.Coming.Contains(drone));
			return bay == null ? "Waiting for a bay" : $"To bay {bay.Number}";
		}
		if (drone.Report.Does == Does.Leaves) return "Leaving the ship";
		if (Target(drone) is { } target) return target.definition != null ? target.definition.unitName : target.unitName;
		return drone.Duty.Order switch
		{
			Order.Escort => drone.Duty.Whom,
			Order.Hold => "Nothing in sight",
			_ => "Searching"
		};
	}

	/// <summary>In its line under its launcher or kind: how it is.</summary>
	private string State(int number)
	{
		var berth = carrier.At(number, out var left);
		return berth switch
		{
			Berth.Out => TaskOf(carrier.Out(number)),
			Berth.Leaving => "Leaving the ship",
			Berth.Ready => "Ready",
			Berth.Rearming => $"Rearming {Clock(left)}",
			Berth.Building => $"Replacing {Clock(left)}",
			Berth.Waits => "Waiting for a spare",
			Berth.Dry => "No weapons left",
			Berth.Lost => "Lost",
			Berth.Broken => "Out of action",
			_ => ""
		};
	}

	private static string Clock(float left) => $"{(int)left / 60}:{(int)left % 60:00}";

	private List<Group> Groups()
	{
		if (grouping == Task) return tasks.Select(t => new Group { Name = t, Key = Tasked + t, Drones = carrier.Flying.Where(d => d.Craft != null && TaskOf(d) == t).Select(d => d.Number).OrderBy(n => n).ToList() }).Where(g => g.Drones.Count > 0).ToList();
		var all = Everyone().Where(n => carrier.At(n, out _) != Berth.None).OrderBy(n => n).ToList();
		var groups = grouping == Launcher
			? Carrier.Places.Select(p => new Group { Name = p[..1] + p[1..].ToLowerInvariant(), Key = p, Drones = all.Where(n => carrier.Place(n) == p).ToList() })
			: Arsenal.Tags.Select(s => new Group { Name = s switch { "AIR" => "Air-to-air", "GND" => "Air-to-ground", "GUN" => "Cannon", "SEA" => "Anti-ship", "STK" => "Strike", "DEF" => "Escort", _ => s }, Key = s, Drones = all.Where(n => carrier.Sort(n) == s).ToList() });
		return groups.Where(g => g.Drones.Count > 0).ToList();
	}

	private void Regroup(int step)
	{
		grouping = groupings[(System.Array.IndexOf(groupings, grouping) + step + groupings.Length) % groupings.Length];
		(top, next) = (0, 0f);
	}

	private void Scroll(int lines) => (top, next) = (top + lines, 0f); // List() keeps it within bounds

	private void MakeList(Transform on)
	{
		list = Box(on, In, ListAt, Inner, ListHigh, Color.clear);
		list.GetComponent<Image>().raycastTarget = true;
		list.gameObject.AddComponent<Wheel>().Turned = by => Scroll(by > 0f ? -2 : 2);
		Frame(on, In, ListAt, Inner, ListHigh);
		Text(on, narrow, 12f, In + 8f, ListAt + 1f, 60f, 21f, TextAlignmentOptions.Left, Faint(green, 0.6f)).text = "Group by";
		groupText = Text(on, plain, 12.5f, In + 58f, ListAt + 1f, 120f, 21f, TextAlignmentOptions.Left, green);
		Pressable(on, In + 54f, ListAt + 1f, 18f, 21f).Pressed = () => Regroup(-1);
		Pressable(on, In + 72f, ListAt + 1f, 100f, 21f).Pressed = () => Regroup(1);
		foreach (var (text, x, wide, side) in new[] { ("Weapons", 217f, 66f, TextAlignmentOptions.Left), ("Fuel", 291f, 62f, TextAlignmentOptions.Left), ("Distance", 341f, 66f, TextAlignmentOptions.Right) })
			Text(on, narrow, 12f, In + x, ListAt + 1f, wide, 21f, side, Faint(green, 0.6f)).text = text;
		bar = Drawing<Shape>(on, In, ListAt);
		var half = Lines * LineHigh / 2f;
		Pressable(on, In + Inner - 16f, ListAt + LinesAt, 13f, half).Pressed = () => Scroll(1 - Lines);
		Pressable(on, In + Inner - 16f, ListAt + LinesAt + half, 13f, half).Pressed = () => Scroll(Lines - 1);
		for (var i = 0; i < Lines; i++) rows.Add(NewRow(i));
	}

	private void List()
	{
		groupText.text = $"< {grouping} >";
		var lines = new List<(Group Group, int Number)>();
		foreach (var group in Groups())
		{
			lines.Add((group, 0));
			if (opened.Contains(group.Name)) lines.AddRange(group.Drones.Select(n => ((Group)null, n)));
		}
		top = Mathf.Max(Mathf.Min(top, lines.Count - Lines), 0);
		bar.Wipe();
		if (lines.Count > Lines)
		{
			const float x = Inner - 13f, from = LinesAt + 2f, high = Lines * LineHigh - 2f;
			Vector2[] Part(float a, float b) => Points(x, from + a, x + 7f, from + a, x + 7f, from + b, x, from + b);
			bar.Outline(Part(0f, high), 1f, Faint(green, 0.4f));
			bar.Fill(Part(high * top / lines.Count, high * (top + Lines) / lines.Count), green);
		}
		for (var i = 0; i < Lines; i++)
		{
			var row = rows[i];
			var used = top + i < lines.Count;
			if (row.Root.gameObject.activeSelf != used) row.Root.gameObject.SetActive(used);
			if (!used) continue;
			(row.Group, row.Number) = lines[top + i];
			row.Gauges.Wipe();
			if (row.Group != null) Show(row, row.Group);
			else Show(row, row.Number);
		}
	}

	private void Show(Row row, Group group)
	{
		var open = opened.Contains(group.Name);
		var may = group.Drones.Where(carrier.MayPick).ToList();
		var picked = may.Count > 0 && may.All(carrier.Picked.Contains);
		row.Back.color = Faint(green, picked ? 0.2f : row.Key.Over ? 0.15f : 0.09f);
		row.Mark.enabled = picked;
		(row.Title.text, row.Count.text, row.Name.text, row.Kind.text, row.Doing.text, row.Far.text) = (group.Name, group.Drones.Count.ToString(), "", "", "", "");
		row.Title.color = row.Far.color = picked ? Color.white : Pale;
		const float y = LineHigh / 2f;
		row.Gauges.Fill(open ? Points(11, y - 4, 21, y - 4, 16, y + 4) : Points(12, y - 5, 20, y, 12, y + 5), row.Arrow.Over ? Color.white : green);
		if (open) return;
		// For all of them that fly: what they have left together, and the nearest one's distance.
		var flying = group.Drones.Select(carrier.Out).Where(d => d is { Craft: not null }).ToList();
		if (flying.Count == 0) return;
		var (left, full) = Rounds(flying);
		Gauge(row.Gauges, full == 0 ? 0 : Mathf.Min((left * 6 + full - 1) / full, 6), 6);
		Fuel(row.Gauges, flying.Average(d => d.Report.Fuel));
		row.Far.text = UnitConverter.DistanceReading(flying.Min(Away));
	}

	private void Show(Row row, int number)
	{
		var drone = carrier.Out(number);
		var picked = carrier.Picked.Contains(number);
		row.Back.color = Faint(green, picked ? 0.18f : row.Key.Over ? 0.1f : 0f);
		row.Mark.enabled = picked;
		(row.Title.text, row.Count.text, row.Name.text, row.Kind.text) = ("", "", number.ToString(), carrier.Sort(number));
		row.Doing.text = grouping == Task && drone?.Craft != null ? About(drone) : State(number);
		row.Name.color = row.Doing.color = row.Far.color = picked ? Color.white : Pale;
		row.Kind.color = Faint(picked ? Color.white : Pale, 0.75f);
		row.Far.text = "";
		if (drone?.Craft == null) return;
		var (left, full) = Rounds(new[] { drone });
		var shown = Mathf.Min(full, 6);
		Gauge(row.Gauges, full == 0 ? 0 : (left * shown + full - 1) / full, shown);
		Fuel(row.Gauges, drone.Report.Fuel);
		row.Far.text = UnitConverter.DistanceReading(Away(drone));
	}

	private float Away(Drone drone) => Vector3.Distance(drone.Craft.transform.position, carrier.ship.transform.position);

	private static (int Left, int Full) Rounds(IEnumerable<Drone> drones)
	{
		int left = 0, full = 0;
		foreach (var report in drones.Select(d => d.Report)) (left, full) = (left + report.Left, full + report.Full);
		return (left, full);
	}

	private void Gauge(Shape on, int left, int full)
	{
		const float y = LineHigh / 2f;
		for (var k = 0; k < full; k++)
		{
			var box = Points(217 + k * 10, y - 5.5f, 224 + k * 10, y - 5.5f, 224 + k * 10, y + 5.5f, 217 + k * 10, y + 5.5f);
			if (k < left) on.Fill(box, green);
			else on.Outline(box, 1f, Faint(green, 0.4f));
		}
	}

	private void Fuel(Shape on, float level)
	{
		const float y = LineHigh / 2f, wide = 54f;
		level = Mathf.Clamp01(level);
		on.Fill(Points(291, y - 3.5f, 291 + wide * level, y - 3.5f, 291 + wide * level, y + 3.5f, 291, y + 3.5f), level < 0.3f ? amber : green);
		on.Outline(Points(291, y - 3.5f, 291 + wide, y - 3.5f, 291 + wide, y + 3.5f, 291, y + 3.5f), 1f, Faint(green, 0.4f));
	}

	private Row NewRow(int line)
	{
		var row = new Row { Root = Box(list, 2f, LinesAt + line * LineHigh + 1f, Inner - 20f, LineHigh - 2f, Color.clear) };
		row.Back = row.Root.GetComponent<Image>();
		row.Back.raycastTarget = true;
		row.Key = row.Root.gameObject.AddComponent<Key>();
		row.Key.Pressed = () =>
		{
			if (row.Group == null) Toggle(row.Number);
			else Quick(row.Group.Key);
		};
		row.Mark = Box(row.Root, 0f, 0f, 3f, LineHigh - 2f, Color.white).GetComponent<Image>();
		// (places on the panel are from the list's edge, the row begins 2 to the right and 1 below its line)
		TextMeshProUGUI Cell(TMP_FontAsset font, float size, float x, float wide, TextAlignmentOptions side) => Text(row.Root, font, size, x - 2f, 0f, wide, LineHigh - 2f, side, Color.white);
		row.Title = Cell(narrow, 14f, 27f, 150f, TextAlignmentOptions.Left);
		row.Count = Cell(plain, 14f, 180f, 28f, TextAlignmentOptions.Right);
		row.Name = Cell(plain, 14f, 27f, 30f, TextAlignmentOptions.Left);
		row.Kind = Cell(plain, 12f, 54f, 40f, TextAlignmentOptions.Left);
		row.Doing = Cell(narrow, 13f, 86f, 126f, TextAlignmentOptions.Left);
		row.Doing.overflowMode = TextOverflowModes.Ellipsis;
		row.Far = Cell(plain, 12.5f, 341f, 66f, TextAlignmentOptions.Right);
		row.Gauges = Drawing<Shape>(row.Root, -2f, -1f);
		row.Arrow = Pressable(row.Root, 0f, 0f, 24f, LineHigh - 2f);
		row.Arrow.Pressed = () =>
		{
			next = 0f;
			if (row.Group == null) Toggle(row.Number);
			else if (!opened.Remove(row.Group.Name)) opened.Add(row.Group.Name);
		};
		return row;
	}
}

// The mouse wheel over the list.
internal sealed class Wheel : MonoBehaviour, IScrollHandler
{
	public System.Action<float> Turned;

	public void OnScroll(PointerEventData eventData)
	{
		if (eventData.scrollDelta.y != 0f) Turned?.Invoke(eventData.scrollDelta.y);
	}
}
