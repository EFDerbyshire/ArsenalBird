using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArsenalBirdTest;

// The panel beside the map from which the drones are led, behind a button of its own in the row of the game's. The game opens and closes it (MFDScreen); it only does something aboard the Arsenal Bird.
internal sealed partial class DronePanel : MonoBehaviour
{
	private const float Wide = 454f, High = 916f, Edge = 3f, In = 11f, Inner = Wide - 2f * In;
	private const float ShipAt = 40f, ShipHigh = 366f, SumAt = 412f, ListAt = 468f, FilterAt = 716f, MostAt = 746f, PickAt = 774f, OrdersAt = 806f, HintAt = 841f, HintHigh = 37f, AgainAt = 879f;
	private const string Title = "ARSENAL BIRD DRONE CONTROL", Name = "DRN", Nothing = "-";
	internal const string Shared = "Drone panel of our own ships"; // what such a panel is called in every mod of ours: they share one button

	internal static DronePanel Shown { get; private set; }
	/// <summary>Hunt or Hold, while the captain is to click on the map where.</summary>
	internal static Order Asks { get; private set; }
	private static int asked; // the frame in which the answer came

	private MFDScreen screen;
	private RectTransform panel;
	private TextMeshProUGUI like;
	private TMP_FontAsset narrow, plain;
	private Carrier carrier;
	private float next, saysUntil;
	private string says;
	private Vector3 pressed;
	private bool down;

	private Color green, amber, red, blue;
	private GameObject content;
	private TextMeshProUGUI title, away, sum, stores, portBays, starboardBays, hint, again;
	private readonly TextMeshProUGUI[] numbers = new TextMeshProUGUI[Carrier.Tubes], kinds = new TextMeshProUGUI[Carrier.Tubes], codes = new TextMeshProUGUI[Carrier.Tubes];
	private readonly Cell[] cells = new Cell[Carrier.Tubes];
	private readonly object[] seen = new object[Carrier.Tubes]; // what each cell was last drawn from
	private const string All = "ALL", Ready = "READY", Flying = "FLYING", None = "NONE", Tasked = "#"; // before a task: a group of the list (DroneList.cs)
	private string sort, place, state = All; // what the keys above the orders choose from: kind of drone and launcher (null: any), and what the drones are doing
	private int most; // at most so many of them; 0: all
	private List<int> quick; // what those keys chose last
	private TextMeshProUGUI mostText;
	private readonly Dictionary<string, (Key Key, Image Back, TextMeshProUGUI Text)> filters = new();
	private (Key Key, Image Back, TextMeshProUGUI Text) cancel;
	private GameObject cancels;
	private readonly Dictionary<Order, (Key Key, Image Back, TextMeshProUGUI Text)> orders = new();

	// ---- the game's side

	internal static DronePanel Make(VirtualMFD display, Button button, Transform beside)
	{
		var root = new GameObject(Shared, typeof(RectTransform)) { layer = beside.gameObject.layer };
		root.SetActive(false);
		root.transform.SetParent(beside, false);
		((RectTransform)root.transform).sizeDelta = Vector2.zero;
		var made = root.AddComponent<DronePanel>();
		var panel = Box(root.transform, 0f, 0f, Wide, High, new Color(0.33f, 0.345f, 0.353f, 0.95f));
		(panel.anchorMin, panel.anchorMax, panel.pivot, panel.anchoredPosition) = (Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(1f, 0.5f), new Vector2(0f, -22f)); // higher up than the game's panels, or its lower end would be off the screen
		var screen = root.AddComponent<MFDScreen>();
		screen.virtualMFD = display;
		screen.label = button.GetComponentsInChildren<TextMeshProUGUI>(true).First();
		screen.highlight = button.GetComponentsInChildren<Image>(true).First(i => i.name == "Highlight");
		screen.shortName = Nothing;
		screen.displayPanel = panel.gameObject;
		screen.aircraftOnly = true;
		(made.screen, made.panel, made.like, made.button) = (screen, panel, screen.label, button);
		panel.gameObject.SetActive(false);
		root.SetActive(true);
		return made;
	}

	private Button button;

	/// <summary>The button is for the ship the player is aboard: her panel takes the place of another ship's. False while it isn't this one's.</summary>
	private bool Mine()
	{
		var (display, screens) = (screen.virtualMFD, screen.virtualMFD.leftScreens);
		var place = display.leftButtons.IndexOf(button);
		if (screens[place] == screen) return true;
		if (carrier == null) return false;
		Close(screens[place]);
		screens[place] = screen;
		return true;
	}

	// Not by pressing its button: that does nothing while the player has no vehicle, and the map would open it again.
	private void Close(MFDScreen which)
	{
		if (which == null) return;
		var display = screen.virtualMFD;
		if (which.isActive) which.CloseScreen(-display.hidePos);
		if (display.activeLeft == which) display.activeLeft = null;
	}

	private void Update()
	{
		var mine = GameManager.GetLocalAircraft(out var craft) && craft != null && !craft.disabled && Ship.Is(craft) ? craft : null;
		if (carrier == null || carrier.ship != mine)
		{
			Asks = Order.Free;
			carrier = mine != null ? mine.GetComponent<Carrier>() : null;
			next = 0f;
			(sort, place, state, most, quick) = (null, null, All, 0, null);
		}
		if (carrier == null) Close(screen); // not on this ship, or it is lost
		if (!Mine()) { Shown = null; return; }
		button.enabled = carrier != null;
		screen.shortName = carrier != null ? Name : Nothing;
		if (like.text != screen.shortName) like.text = screen.shortName;

		Shown = screen.isActive && DynamicMap.mapMaximized && carrier != null ? this : null;
		if (Shown == null) { Asks = Order.Free; return; }
		if (content == null) Fill();
		Listen();
		if (Time.unscaledTime < next) return;
		next = Time.unscaledTime + 0.15f;
		Refresh();
	}

	private void OnDestroy()
	{
		if (Shown == this) (Shown, Asks) = (null, Order.Free);
	}

	// ---- a place on the map

	/// <summary>A click that chooses a place is not one on whatever is there.</summary>
	internal static bool TakesClicks => Asks != Order.Free || asked == Time.frameCount;

	private void Listen()
	{
		if (Asks == Order.Free) { down = false; return; }
		// Only the left button: with the right one autopilot mods set the ship's route.
		if (carrier.Picked.Count == 0) { Ask(Order.Free); return; }
		var map = SceneSingleton<DynamicMap>.i;
		if (Input.GetMouseButtonDown(0)) (down, pressed) = (map.IsCursorInMapRectangle(), Input.mousePosition);
		else if (Input.GetMouseButtonUp(0) && down)
		{
			down = false;
			if ((Input.mousePosition - pressed).sqrMagnitude < 100f) Answer(); // otherwise the map was moved
		}
	}

	internal static void Answer()
	{
		if (Shown == null || Asks == Order.Free || !SceneSingleton<DynamicMap>.i.TryGetCursorCoordinates(out var at)) return;
		var order = Asks;
		asked = Time.frameCount;
		if (order == Order.Escort) { Shown.Escort(MapMarks.Friend()); return; }
		Shown.Give(new Duty { Order = order, There = true, Point = at });
	}

	private void Escort(Unit unit)
	{
		if (unit == null) { Say("Nothing of ours there. Click a friendly unit, or press ESCORT again to protect the ship."); return; }
		if (unit == carrier.ship) { Give(new Duty { Order = Order.Escort }); return; }
		var drone = unit is Aircraft craft && Carrier.Of(craft) is { } its && its.Carrier == carrier ? its : null;
		if (drone is { Home: true }) Say($"Drone {drone.Number} is on its way home. Click another unit.");
		else Give(new Duty { Order = Order.Escort, Guard = unit, Lead = drone?.Number ?? 0 });
	}

	private void Ask(Order order)
	{
		Asks = order;
		down = false;
		next = 0f;
	}

	// ---- keys

	private void Press(Order order)
	{
		saysUntil = 0f;
		next = 0f;
		if (carrier.Picked.Count == 0) { Say("Choose drones first: here, or by clicking them on the map."); return; }
		switch (order)
		{
			case Order.Hunt when Asks == Order.Hunt:
				Give(new Duty { Order = Order.Hunt });
				break;
			case Order.Hold when Asks == Order.Hold:
				Ask(Order.Free);
				break;
			case Order.Escort when Asks == Order.Escort:
				Give(new Duty { Order = Order.Escort });
				break;
			case Order.Hunt:
			case Order.Hold:
			case Order.Escort:
				Ask(order);
				break;
			case Order.Attack:
				var targets = carrier.ship.weaponManager.GetTargetList().Where(t => t != null && !t.disabled && t.NetworkHQ != null && t.NetworkHQ != carrier.ship.NetworkHQ).Distinct().ToList();
				if (targets.Count == 0) { Ask(Order.Free); Say("Mark targets first, for example by clicking them on the map."); }
				else Give(new Duty { Order = Order.Attack, Targets = targets });
				break;
			default:
				Give(new Duty { Order = order });
				break;
		}
	}

	private void Give(Duty duty)
	{
		if (carrier.Guest) carrier.Ask(duty, carrier.Picked); // who can't comes with the host's answer
		var unfit = carrier.Guest ? new List<int>() : carrier.Give(duty);
		Ask(Order.Free);
		Refused(duty, unfit);
	}

	/// <summary>Says which of the drones can't follow an order, and why.</summary>
	internal void Refused(Duty duty, List<int> unfit)
	{
		if (duty.Order == Order.Escort)
		{
			if (unfit.Count == 1 && unfit[0] == duty.Lead) { if (carrier.Picked.Count == 1) Say("A drone can't escort itself."); } // chosen along with its escorts
			else if (unfit.Count > 0) Say($"{Drones(unfit.Where(n => n != duty.Lead).ToList())} can't: drone {duty.Lead} is already escorting that way round.");
		}
		else if (unfit.Count > 0) Say($"{Drones(unfit)} {(unfit.Count == 1 ? "carries" : "carry")} nothing that can hurt {(duty.Targets.Count == 1 ? "that target" : "those targets")}.");
	}

	/// <summary>Whether the drones chosen are still those the keys chose, none added or left out by hand.</summary>
	private bool Still => quick != null && carrier.Picked.SetEquals(quick);

	private void Choose()
	{
		// First those that wait for an order, then those out there with the most left to fire, last those on their way home or being made ready.
		(int, float) Rank(int number) => carrier.At(number, out _) switch
		{
			Berth.Ready when !carrier.WillLaunch(number) => (0, 0f),
			Berth.Out when carrier.Out(number) is { Home: false } drone => (1, -Left(drone)),
			Berth.Out => (2, 0f),
			_ => (3, 0f)
		};
		bool Fits(int number) => carrier.MayPick(number) && (sort == null || carrier.Sort(number) == sort) && (place == null || carrier.Place(number) == place) && state switch
		{
			Ready => carrier.At(number, out _) == Berth.Ready && !carrier.WillLaunch(number), // not those already on their way out
			Flying => carrier.At(number, out _) == Berth.Out,
			All => true,
			_ => carrier.Out(number) is { } drone && Tasked + TaskOf(drone) == state
		};
		var fit = Everyone().Where(Fits).OrderBy(Rank).ThenBy(n => n).ToList();
		quick = most > 0 ? fit.Take(most).ToList() : fit;
		carrier.Picked.Clear();
		carrier.Picked.UnionWith(quick);
		(saysUntil, next) = (0f, 0f);
		if (quick.Count == 0) Say("No drone fits that right now.");
	}

	private IEnumerable<int> Everyone() => Enumerable.Range(1, Carrier.Tubes).Concat(carrier.Flying.Select(d => d.Number)).Distinct();

	private void Clear()
	{
		carrier.Picked.Clear();
		(sort, place, state, most, quick, saysUntil, next) = (null, null, All, 0, null, 0f, 0f);
	}

	private void Quick(string key)
	{
		if (key == None) { Clear(); return; }
		if (!Still) (sort, place, state) = (null, null, All); // none of them is lit
		if (key.StartsWith(Tasked) && state == key) // that group again
		{
			carrier.Picked.Clear();
			(state, quick, saysUntil, next) = (All, null, 0f, 0f);
			return;
		}
		if (key is All or Ready or Flying || key.StartsWith(Tasked)) state = key;
		else
		{
			if (Arsenal.Tags.Contains(key)) sort = sort == key ? null : key;
			else place = place == key ? null : key;
			if (sort == null && place == null && state == All) // the last one let go of
			{
				carrier.Picked.Clear();
				(quick, saysUntil, next) = (null, 0f, 0f);
				return;
			}
		}
		Choose();
	}

	private void Most(int step)
	{
		most = (most + step + Carrier.Tubes) % Carrier.Tubes;
		next = 0f;
		if (Still) Choose();
	}

	private static float Left(Drone drone)
	{
		return drone.Craft != null && drone.Report is { Full: > 0 } report ? (float)report.Left / report.Full : 0f;
	}

	private void Toggle(int number)
	{
		carrier.Pick(number);
		next = 0f;
	}

	private void Say(string text) => (says, saysUntil, next) = (text, Time.unscaledTime + 5f, 0f);

	internal static string Drones(ICollection<int> numbers)
	{
		var each = numbers.Select(n => n.ToString()).ToList();
		return each.Count == 1 ? $"Drone {each[0]}" : $"Drones {string.Join(", ", each.Take(each.Count - 1))} and {each[^1]}";
	}

	// ---- how it looks

	private void Fill()
	{
		plain = like.font;
		narrow = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().Where(f => f.name.StartsWith("Barlow")).OrderBy(f => f.name.Contains("Medium") ? 0 : f.name.Contains("Regular") ? 1 : 2).ThenBy(f => f.name.Length).FirstOrDefault() ?? plain;
		var theme = ThemeManager.Active.ColorTheme;
		(green, amber, red, blue) = (Opaque(like.color), Opaque(theme.Warning), Opaque(theme.Alert), Opaque(theme.MapIconFriendly));
		var ground = Box(panel, Edge, Edge, Wide - 2f * Edge, High - 2f * Edge, new Color(0f, 0f, 0f, 0.95f));
		ground.GetComponent<Image>().raycastTarget = true;
		title = Text(panel, plain, 15f, In, 12f, Inner, 20f, TextAlignmentOptions.Center, green);
		title.text = Title;
		away = Text(panel, narrow, 15f, In + 20f, 60f, Inner - 40f, 80f, TextAlignmentOptions.Top, Color.white);
		away.textWrappingMode = TextWrappingModes.Normal;
		away.text = "Waiting for word of the drones from the host of the game.";
		content = new GameObject("Content", typeof(RectTransform)) { layer = panel.gameObject.layer };
		content.transform.SetParent(panel, false);
		Put((RectTransform)content.transform, 0f, 0f, Wide, High);
		var on = content.transform;

		Frame(on, In, ShipAt, Inner, ShipHigh);
		var hull = Drawing<Shape>(on, In, ShipAt);
		// Her from above, nose up: deeper than she is, so that all bays have room.
		Vector2[] Both(params float[] half) // how far to the side, y
		{
			var points = new List<Vector2>();
			for (var i = 0; i < half.Length; i += 2) points.Add(new Vector2(Amid + half[i], -half[i + 1]));
			for (var i = half.Length - 2; i >= 0; i -= 2) points.Add(new Vector2(Amid - half[i], -half[i + 1]));
			return points.ToArray();
		}
		hull.Fill(Both(9, 22, 16, 48, 16, 336, 0, 350), Faint(green, 0.05f));
		foreach (var side in new[] { -1f, 1f }) hull.Fill(Points(Amid + side * 16f, 46, Amid + side * 214f, 72, Amid + side * 214f, 360, Amid + side * 16f, 336), Faint(green, 0.05f));
		hull.Outline(Both(9, 22, 16, 46, 214, 72, 214, 360, 16, 336, 0, 350), 1.5f, green);
		portBays = Text(on, plain, 11f, In + 6f, ShipAt + 3f, 190f, 16f, TextAlignmentOptions.Left, green);
		starboardBays = Text(on, plain, 11f, In + Inner - 196f, ShipAt + 3f, 190f, 16f, TextAlignmentOptions.Right, green);
		for (var i = 0; i < Carrier.Tubes; i++) Tube(on, i + 1);

		Frame(on, In, SumAt, Inner, 50f);
		sum = Text(on, narrow, 14f, In + 10f, SumAt + 4f, Inner - 20f, 21f, TextAlignmentOptions.Center, green);
		stores = Text(on, narrow, 14f, In + 10f, SumAt + 25f, Inner - 20f, 21f, TextAlignmentOptions.Center, green);

		MakeList(on);

		void Keys(string[] names, float y, float size)
		{
			// The longest name, STARBOARD, gets a wider key.
			float Share(string name) => Mathf.Max(name.Length, names.Length > 6 ? 3 : 6) + 2;
			float each = (Inner - 6f * (names.Length - 1)) / names.Sum(Share), x = In;
			for (var i = 0; i < names.Length; i++)
			{
				var name = names[i];
				filters[name] = Labelled(on, name, size, 1f, x, y, each * Share(name), 26f);
				x += each * Share(name) + 6f;
				filters[name].Key.Pressed = () => Quick(name);
			}
		}
		Keys(Arsenal.Tags.Concat(Carrier.Places).ToArray(), FilterAt, Arsenal.Tags.Length > 3 ? 10.5f : 11.5f);
		Keys(new[] { All, Ready, Flying, None }, PickAt, 13f);
		Text(on, narrow, 14f, In + 4f, MostAt, 300f, 24f, TextAlignmentOptions.Left, Pale).text = "Choose at most";
		mostText = Text(on, plain, 14f, In + Inner - 74f, MostAt, 74f, 24f, TextAlignmentOptions.Center, green);
		Pressable(on, In + Inner - 74f, MostAt, 37f, 24f).Pressed = () => Most(-1);
		Pressable(on, In + Inner - 37f, MostAt, 37f, 24f).Pressed = () => Most(1);
		var each = (Inner - 24f) / 5f;
		var nth = 0;
		foreach (var (order, text) in new[] { (Order.Hunt, "HUNT"), (Order.Attack, "ATTACK"), (Order.Escort, "ESCORT"), (Order.Hold, "HOLD"), (Order.Recall, "RECALL") })
		{
			var made = Labelled(on, text, 14f, 2f, In + nth++ * (each + 6f), OrdersAt, each, 34f);
			made.Key.Pressed = () => Press(order);
			orders[order] = made;
		}
		hint = Text(on, narrow, 14f, In + 4f, HintAt, Inner - 8f, HintHigh, TextAlignmentOptions.Left, Color.white);
		hint.textWrappingMode = TextWrappingModes.Normal;
		cancels = new GameObject("Cancel", typeof(RectTransform)) { layer = content.layer };
		cancels.transform.SetParent(on, false);
		Put((RectTransform)cancels.transform, 0f, 0f, Wide, High);
		cancel = Labelled(cancels.transform, "CANCEL", 13f, 1f, In + Inner - each, HintAt + 6f, each, 26f);
		cancel.Key.Pressed = () => Ask(Order.Free);

		Box(on, In, AgainAt, Inner, 1f, Faint(green, 0.35f));
		Text(on, narrow, 14f, In + 4f, AgainAt + 3f, 300f, 24f, TextAlignmentOptions.Left, Pale).text = "Launch again after rearming";
		again = Text(on, plain, 14f, In + 320f, AgainAt + 3f, Inner - 324f, 24f, TextAlignmentOptions.Right, green);
		Pressable(on, In, AgainAt + 1f, Inner, 27f).Pressed = () =>
		{
			carrier.GoOn(!carrier.Again);
			next = 0f;
		};
	}

	private Color Pale => Color.Lerp(green, Color.white, 0.6f);

	private const float Amid = Inner / 2f; // where her middle line is on the drawing

	// Each group in three columns, from the front backwards, the first on the inside.
	private static Vector2 Place(int number)
	{
		int group = (number - 1) / Carrier.Each, i = (number - 1) % Carrier.Each;
		var side = group % 2 == 0 ? 1f : -1f; // starboard first
		return new Vector2(Amid + side * ((group < 2 ? 36f : 132f) + i % 3 * 30.6f), (group < 2 ? 82f : 99.35f) + i / 3 * 34.7f + i % 3 % 2 * 17.35f);
	}

	private void Tube(Transform on, int number)
	{
		var at = Place(number);
		var cell = cells[number - 1] = Drawing<Cell>(on, In + at.x, ShipAt + at.y);
		(cell.rectTransform.pivot, cell.rectTransform.sizeDelta, cell.raycastTarget) = (Vector2.one * 0.5f, new Vector2(2f * Cell.Size, 2f * Cell.Size), true);
		cell.gameObject.AddComponent<Key>().Pressed = () => Toggle(number);
		numbers[number - 1] = Text(on, plain, 14f, In + at.x - 20f, ShipAt + at.y - 20f, 40f, 20f, TextAlignmentOptions.Center, Color.white);
		numbers[number - 1].text = number.ToString();
		kinds[number - 1] = Text(on, plain, 11f, In + at.x - 22f, ShipAt + at.y - 6.5f, 44f, 14f, TextAlignmentOptions.Center, Color.white);
		codes[number - 1] = Text(on, plain, 9.5f, In + at.x - 22f, ShipAt + at.y + 3.5f, 44f, 14f, TextAlignmentOptions.Center, green);
	}

	private void Refresh()
	{
		var linked = carrier.Linked;
		if (away.gameObject.activeSelf == linked) away.gameObject.SetActive(!linked);
		if (content.activeSelf != linked) content.SetActive(linked);
		if (!linked) return;
		carrier.Picked.RemoveWhere(n => !carrier.MayPick(n));
		quick?.RemoveAll(n => !carrier.MayPick(n));

		int ready = 0, rearming = 0, replacing = 0, lost = 0;
		for (var number = 1; number <= Carrier.Tubes; number++)
		{
			var berth = carrier.At(number, out var left);
			if (berth == Berth.Ready) ready++;
			else if (berth == Berth.Rearming) rearming++;
			else if (berth is Berth.Building or Berth.Waits) replacing++;
			else if (berth == Berth.Lost) lost++;
			Draw(number, berth, left);
		}
		sum.text = Figures(new[] { ("Flying", carrier.Flying.Count), ("Ready", ready), ("Rearming", rearming), ("Replacing", replacing), ("Lost", lost) });
		stores.text = Figures(carrier.Kits.Select(k => ($"Spare {Arsenal.Tag(k)}", carrier.Spares(k))).Append(("Reloads Left", carrier.Loads)));
		var fast = carrier.TooFast && carrier.Flying.Any(d => d.Home);
		(title.text, title.color) = fast ? ($"TOO FAST FOR RECOVERY: SLOW TO {UnitConverter.SpeedReading(Paths.Recall).ToUpperInvariant()}", amber) : (Title, green);
		Wing(portBays, "PORT", -1f);
		Wing(starboardBays, "STARBOARD", 1f);
		List();
		foreach (var (order, key) in orders)
		{
			var on = Asks == order;
			key.Back.color = on ? green : key.Key.Over ? Faint(green, 0.2f) : Color.clear;
			key.Text.color = on ? new Color(0.02f, 0.07f, 0.02f) : carrier.Picked.Count > 0 ? green : Faint(green, 0.5f);
		}
		foreach (var (name, key) in filters)
		{
			var on = Still && (name == sort || name == place || name == state);
			key.Back.color = on ? green : key.Key.Over ? Faint(green, 0.2f) : Color.clear;
			key.Text.color = on ? new Color(0.02f, 0.07f, 0.02f) : green;
		}
		mostText.text = most == 0 ? "< ALL >" : $"< {most} >";
		var asks = Asks != Order.Free;
		if (cancels.activeSelf != asks) cancels.SetActive(asks);
		cancel.Back.color = cancel.Key.Over ? Faint(green, 0.2f) : Color.clear;
		hint.rectTransform.sizeDelta = new Vector2(Inner - 8f - (asks ? (Inner - 24f) / 5f + 6f : 0f), HintHigh);
		hint.text = Hint();
		again.text = carrier.Again ? "< ON >" : "< OFF >";
	}

	private static string Figures(IEnumerable<(string, int)> all) => string.Join("     ", all.Select(p => $"{p.Item1} <color=#FFFFFF>{p.Item2}</color>"));

	private void Draw(int number, Berth berth, float left)
	{
		var drone = carrier.Out(number);
		var (code, colour) = berth switch
		{
			Berth.Ready => ("RDY", green),
			Berth.Leaving => ("LCH", blue),
			Berth.Out => (Code(drone), blue),
			Berth.Rearming or Berth.Building => (Clock(left), berth == Berth.Building ? red : amber), // red: that drone is gone, until there is a new one
			Berth.Waits => ("WAIT", red),
			Berth.Dry => ("DRY", red),
			Berth.Broken => ("HIT", red),
			Berth.Lost => ("LOST", red),
			_ => ("-", Faint(green, 0.4f))
		};
		var picked = carrier.Picked.Contains(number);
		var over = cells[number - 1].GetComponent<Key>().Over;
		var kind = Arsenal.Tag(carrier.TubeOf(number)?.kit);
		var state = (code, kind, picked, over);
		if (state.Equals(seen[number - 1])) return;
		seen[number - 1] = state;
		(codes[number - 1].text, codes[number - 1].color, kinds[number - 1].text) = (code, colour, kind);
		var cell = cells[number - 1];
		var shape = Shape.Round(Vector2.zero, Cell.Size, 6);
		cell.Wipe();
		cell.Fill(shape, Faint(colour, (berth == Berth.Ready ? 0.32f : 0.1f) + (over ? 0.15f : 0f)));
		if (berth is Berth.Rearming or Berth.Building)
		{
			var done = Shape.Below(shape, Mathf.Lerp(-0.866f, 0.866f, 1f - left / Mathf.Max(carrier.Takes(berth), 1f)) * Cell.Size);
			if (done.Length > 2) cell.Fill(done, Faint(colour, 0.28f));
		}
		cell.Outline(shape, picked ? 3f : 1.6f, picked ? Color.white : colour);
	}

	internal static string Code(Drone drone) => drone.Craft == null ? "" : drone.Report.Does switch
	{
		Does.Returns => "RTN",
		Does.Leaves => "LCH",
		_ => drone.Duty.Order switch { Order.Attack => "ATK", Order.Escort => "ESC", Order.Hold => "HLD", Order.Recall => "RTN", _ => "HNT" }
	};

	private void Wing(TextMeshProUGUI text, string name, float side)
	{
		var these = carrier.Bays.Where(b => b.Opening.x * side > 0f).ToList();
		var coming = these.SelectMany(b => b.Coming).Select(d => d.Number).OrderBy(n => n).ToList();
		var (whole, open) = (these.Any(b => b.Whole), these.Any(b => b.Busy || b.Wanted));
		text.text = $"{name}: {(!whole ? "OUT OF ACTION" : coming.Count > 3 ? $"{coming.Count} DRONES INBOUND" : coming.Count > 0 ? $"NO. {string.Join(", ", coming)} INBOUND" : open ? "BAYS OPEN" : "CLOSED")}";
		text.color = !whole ? red : open ? amber : green;
	}

	private string Hint()
	{
		if (Time.unscaledTime < saysUntil) return says;
		var picked = carrier.Picked;
		if (picked.Count == 0) return "Choose drones here or on the map, then give them an order.";
		var inside = picked.Where(n => carrier.At(n, out _) == Berth.Ready).ToList();
		var later = picked.Where(n => carrier.At(n, out _) is Berth.Rearming or Berth.Building or Berth.Waits).ToList();
		var first = picked.Count > 4 ? "" : (inside.Count > 0 ? $" {Drones(inside)} {(inside.Count == 1 ? "launches" : "launch")} first." : "") + (later.Count > 0 ? $" {Drones(later)} {(later.Count == 1 ? "launches" : "launch")} once ready." : "");
		var one = picked.Count == 1;
		var aboard = inside.Count + later.Count == 0 ? "" : one ? " It launches first." : " Those aboard launch first."; // short: CANCEL stands beside it
		return (picked.Count > 6 ? $"{picked.Count} drones" : Drones(picked)) + Asks switch
		{
			Order.Hunt => $": click the map for where to hunt, or press HUNT again to roam freely.{aboard}",
			Order.Hold => $": click the map for where to hold.{aboard}",
			Order.Escort => $": click a friendly unit to escort it, or press ESCORT again to protect the ship.{aboard}",
			_ => $" chosen. Give {(one ? "it" : "them")} an order.{first}"
		};
	}

	// ---- pieces. Everything is placed from the upper left corner, y downwards.

	private static Color Faint(Color colour, float alpha) => new(colour.r, colour.g, colour.b, alpha);

	private static Color Opaque(Color colour) => Faint(colour, 1f);

	private static Vector2[] Points(params float[] numbers)
	{
		var points = new Vector2[numbers.Length / 2];
		for (var i = 0; i < points.Length; i++) points[i] = new Vector2(numbers[2 * i], -numbers[2 * i + 1]);
		return points;
	}

	private static void Put(RectTransform what, float x, float y, float wide, float high)
	{
		what.anchorMin = what.anchorMax = what.pivot = new Vector2(0f, 1f);
		what.anchoredPosition = new Vector2(x, -y);
		what.sizeDelta = new Vector2(wide, high);
	}

	private static T New<T>(Transform on, string name) where T : Graphic
	{
		var made = new GameObject(name, typeof(RectTransform)) { layer = on.gameObject.layer };
		made.transform.SetParent(on, false);
		var graphic = made.AddComponent<T>();
		graphic.raycastTarget = false;
		return graphic;
	}

	private static RectTransform Box(Transform on, float x, float y, float wide, float high, Color colour)
	{
		var image = New<Image>(on, "Box");
		image.color = colour;
		Put(image.rectTransform, x, y, wide, high);
		return image.rectTransform;
	}

	private static T Drawing<T>(Transform on, float x, float y) where T : Shape
	{
		var shape = New<T>(on, "Drawing");
		Put(shape.rectTransform, x, y, Inner, High);
		return shape;
	}

	internal static TextMeshProUGUI Text(Transform on, TMP_FontAsset font, float size, float x, float y, float wide, float high, TextAlignmentOptions side, Color colour)
	{
		var text = New<TextMeshProUGUI>(on, "Text");
		(text.font, text.fontSize, text.alignment, text.color, text.textWrappingMode, text.overflowMode) = (font, size, side, colour, TextWrappingModes.NoWrap, TextOverflowModes.Overflow);
		Put(text.rectTransform, x, y, wide, high);
		return text;
	}

	private void Frame(Transform on, float x, float y, float wide, float high)
	{
		var frame = Drawing<Shape>(on, x, y);
		frame.Outline(Points(0.5f, 0.5f, wide - 0.5f, 0.5f, wide - 0.5f, high - 0.5f, 0.5f, high - 0.5f), 1f, green);
	}

	private static Key Pressable(Transform on, float x, float y, float wide, float high)
	{
		var box = Box(on, x, y, wide, high, Color.clear);
		box.GetComponent<Image>().raycastTarget = true;
		return box.gameObject.AddComponent<Key>();
	}

	private (Key Key, Image Back, TextMeshProUGUI Text) Labelled(Transform on, string label, float size, float border, float x, float y, float wide, float high)
	{
		var key = Pressable(on, x, y, wide, high);
		var frame = Drawing<Shape>(on, x, y);
		var half = border / 2f;
		frame.Outline(Points(half, half, wide - half, half, wide - half, high - half, half, high - half), border, green);
		var text = Text(on, plain, size, x, y, wide, high, TextAlignmentOptions.Center, green);
		text.text = label;
		return (key, key.GetComponent<Image>(), text);
	}
}

// One more button in the row beside the map: the first that nobody uses, after the game and all other mods have taken theirs.
[HarmonyPatch(typeof(VirtualMFD), nameof(VirtualMFD.SetupButtons))]
internal static class PanelPatch
{
	[HarmonyPriority(-100)]
	private static void Prefix(VirtualMFD __instance)
	{
		var (buttons, screens) = (__instance.leftButtons, __instance.leftScreens);
		if (buttons == null || screens == null) return;
		var beside = screens.FirstOrDefault(s => s != null);
		if (beside == null || beside.transform.parent.GetComponentInChildren<DronePanel>(true) != null) return; // there already
		for (var i = 0; i < buttons.Count; i++)
		{
			var taken = i < screens.Count && screens[i] != null;
			if (taken && screens[i].name != DronePanel.Shared) continue;
			var panel = DronePanel.Make(__instance, buttons[i], beside.transform.parent).GetComponent<MFDScreen>();
			while (screens.Count <= i) screens.Add(null);
			if (!taken) screens[i] = panel; // else another ship of ours has the button, and this one's panel takes it over once the player is aboard (Mine)
			return;
		}
		Plugin.Log.LogWarning("No free button beside the map for the drone panel");
	}
}
