// Presses the panel's keys in a made-up situation, looks whether the right orders come of it, and writes what the panel and the map show as a web page.
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using System.Text; using ArsenalBirdTest; using TMPro; using UnityEngine; using UnityEngine.EventSystems; using UnityEngine.UI;
static class Show
{
    static StringBuilder svg = new(); static int bad; static void Must(bool ok, string what) { Console.WriteLine($"{(ok ? "ok " : "BAD")} {what}"); if (!ok) bad++; }
    static string C(Color c) => $"rgb({(int)(c.r * 255)},{(int)(c.g * 255)},{(int)(c.b * 255)})";
    static void Walk(Transform t, (float x, float y, float w, float h) p, float scale)
    {
        if (!t.gameObject.activeSelf) return; var r = ((RectTransform)t).In(p); float s = scale * t.localScale.x;
        foreach (var g in t.gameObject.parts.OfType<Graphic>().Where(g => g.enabled))
        {
            if (g is Image i) svg.Append(FormattableString.Invariant($"<rect x='{r.x}' y='{-r.y - r.h}' width='{r.w}' height='{r.h}' fill='{C(i.color)}' fill-opacity='{i.color.a}'/>"));
            if (g is Shape sh) { var m = sh.Mesh(); float ox = r.x + r.w * sh.rectTransform.pivot.x, oy = r.y + r.h * sh.rectTransform.pivot.y; for (int k = 0; k < m.tris.Count; k += 3) { var v = m.tris.Skip(k).Take(3).Select(q => m.verts[q]).ToArray(); var a = v.Average(q => q.Of.a); if (a > 0) svg.Append(FormattableString.Invariant($"<polygon points='{string.Join(" ", v.Select(q => FormattableString.Invariant($"{ox + q.At.x:0.##},{-oy - q.At.y:0.##}")))}' fill='{C(v[0].Of)}' fill-opacity='{a:0.##}' shape-rendering='{(v.All(q => q.Of.a == a) ? "crispEdges" : "auto")}'/>")); } }
            if (g is TextMeshProUGUI x)
            {
                var just = x.alignment switch { TextAlignmentOptions.Center => "center", TextAlignmentOptions.Top => "center", TextAlignmentOptions.Right => "flex-end", _ => "flex-start" };
                var text = System.Text.RegularExpressions.Regex.Replace(x.text.Replace("  ", "\u00a0 ").Replace("< ON >", "&lt; ON &gt;"), "<color=(#\\w+)>(.*?)</color>", "<b style='color:$1'>$2</b>");
                svg.Append(FormattableString.Invariant($"<foreignObject x='{r.x}' y='{-r.y - r.h * (s == 1 ? 1 : .5f) - (s == 1 ? 0 : r.h * s / 2) + (s == 1 ? 0 : r.h / 2 * 0)}' width='{r.w * s}' height='{r.h * s}' overflow='visible'><div xmlns='http://www.w3.org/1999/xhtml' style=\"width:{r.w * s}px;height:{r.h * s}px;display:flex;align-items:{(x.alignment == TextAlignmentOptions.Top ? "start" : "center")};justify-content:{just};font:500 {x.fontSize * s}px/1.2 {x.font.name};color:{C(x.color)};opacity:{x.color.a};white-space:{(x.textWrappingMode == TextWrappingModes.Normal ? "normal" : "pre")};text-align:{(x.alignment == TextAlignmentOptions.Top ? "center" : "left")}\"><span style='{(x.overflowMode == TextOverflowModes.Ellipsis ? "overflow:hidden;text-overflow:ellipsis;max-width:100%" : "")}'>{text}</span></div></foreignObject>"));
            }
        }
        foreach (var c in t.children) Walk(c, r, s);
    }
    static void Call(object o, string m) => o.GetType().GetMethod(m, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(o, null);
    static int Main(string[] args)
    {
        var mono = new TMP_FontAsset { name = "Brass Mono" }; Resources.All.Add(new TMP_FontAsset { name = "Barlow-Medium SDF" }); Resources.All.Add(mono);
        var hq = new HQ(); var foe = new HQ(); var target = new GameObject("e").AddComponent<Unit>(); (target.NetworkHQ, target.at, target.definition) = (foe, new(-29000, 0, 14000), new() { unitName = "Linebreaker IFV" });
        var ship = new GameObject("Carrier").AddComponent<Aircraft>(); ship.NetworkHQ = hq; ship.at = new(7800, 0, -2000); var carrier = ship.gameObject.AddComponent<Carrier>(); carrier.ship = ship; GameManager.Mine = ship; ship.transform.position = new(7800, 0, -2000);
        void Fly(int n, Order o, float x, float z, int has, float fuel, PilotBaseState s) { var a = new GameObject("d").AddComponent<Aircraft>(); (a.at, a.fuel, a.NetworkHQ) = (new(x, 0, z), fuel, hq); a.transform.position = new(x, 0, z); a.pilots[0].currentState = s; a.weaponStations.Add(new() { Ammo = has, FullAmmo = n > 20 ? 4 : 6 }); var d = new Drone { Carrier = carrier, Number = n, Craft = a, Home = s is Returning, Duty = new() { Order = o } }; if (s is AIPilotCombatModes) d.Duty.Targets.Add(target); carrier.Flying.Add(d); if (s is Returning) { carrier.Bays[n - 1].Coming.Add(d); carrier.Bays[n - 1].Wanted = true; } }
        for (int n = 1; n <= 6; n++) Fly(n, Order.Escort, 5300 + 900 * n, 500 * n, 6 - n % 2, .8f - .03f * n, new Circling()); for (int n = 21; n <= 26; n++) Fly(n, Order.Attack, -27000 + 600 * n, 12500 - 90 * n, n % 4 + 1, .6f, new AIPilotCombatModes { currentTarget = target });
        foreach (var n in new[] { 11, 14, 33, 34, 35, 9 }) Fly(n, Order.Recall, 12800, -3400 - 100 * n, 0, .24f, new Returning());
        foreach (var (n, b, l) in new[] { (12, Berth.Rearming, 38f), (23 + 5, Berth.Building, 74f), (24 + 5, Berth.Waits, 0f), (31, Berth.Lost, 0f), (32, Berth.Rearming, 12f), (40, Berth.Leaving, 0f) }) carrier.berths[n] = (b, l);
        SceneSingleton<DynamicMap>.i = new DynamicMap(); var mfd = new VirtualMFD(); Resources.All.Add(mfd); var row = new GameObject("screens"); ((RectTransform)row.transform).sizeDelta = default;
        for (int i = 0; i < 6; i++) { var b = new GameObject("button").AddComponent<Button>(); mfd.leftButtons.Add(b); var l = new GameObject("MFD_Label").AddComponent<TextMeshProUGUI>(); (l.font, l.color) = (mono, new(.502f, 1, .514f)); l.transform.SetParent(b.transform, false); var h = new GameObject("Highlight").AddComponent<Image>(); h.transform.SetParent(b.transform, false); if (i < 4) { var o = new GameObject("screen").AddComponent<MFDScreen>(); o.transform.SetParent(row.transform, false); mfd.leftScreens.Add(o); } }
        typeof(PanelPatch).GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { mfd });
        var screen = mfd.leftScreens[4]; var panel = screen.GetComponent<DronePanel>(); screen.isActive = true; screen.displayPanel.SetActive(true);
        void Step() { Time.frameCount++; Time.unscaledTime += 1; Call(panel, "Update"); Input.Down = Input.Up = Input.Right = false; }
        Key Find(string label) => panel.GetComponentsInChildren<TextMeshProUGUI>(true).Where(x => x.text == label).Select(t => { var at = t.rectTransform.anchoredPosition; return panel.GetComponentsInChildren<Key>(true).FirstOrDefault(k => { var q = ((RectTransform)k.transform).anchoredPosition; return q.x == at.x && q.y == at.y; }); }).First(k => k != null);
        void Press(Key k) { k.OnPointerClick(new()); Step(); } bool Has(string s) => panel.GetComponentsInChildren<TextMeshProUGUI>(true).Any(t => t.text == s);
        Step(); var tubes = panel.GetComponentsInChildren<Cell>(true); Must(tubes.Length == 80, "eighty bays");
        var at = tubes.Select(c => c.rectTransform.anchoredPosition).ToArray(); var least = Enumerable.Range(0, 80).SelectMany(i => Enumerable.Range(0, i).Select(j => MathF.Sqrt(MathF.Pow(at[i].x - at[j].x, 2) + MathF.Pow(at[i].y - at[j].y, 2)))).Min(); Must(least > 2 * Cell.Size * .866f, $"none over another: {least:0.0}");
        Must(at.All(p => p.x > 11 + 20 && p.x < 443 - 20 && -p.y > 40 + 20 && -p.y < 406 - 17), "all inside the frame");
        Press(Find("INNER PORT")); Must(carrier.Picked.SetEquals(Enumerable.Range(21, 20).Where(n => n != 31)), "INNER PORT: 21 to 40 but the lost one"); Press(Find("READY")); Must(carrier.Picked.SetEquals(Enumerable.Range(21, 20).Except(new[] { 21, 22, 23, 24, 25, 26, 28, 29, 31, 32, 33, 34, 35, 40 })), "READY of those"); Press(Find("NONE"));
        Must(Has("STARBOARD: NO. 9, 11, 14 INBOUND") && Has("PORT: NO. 33, 34, 35 INBOUND"), "says what comes in"); Press(tubes[36].GetComponent<Key>()); Must(carrier.Picked.SetEquals(new[] { 37 }), "a click on a bay"); Press(Find("ESCORT")); Press(Find("ESCORT")); Must(carrier.given is { Order: Order.Escort }, "an order"); Press(tubes[12].GetComponent<Key>());
        Must(Has("ARSENAL BIRD DRONE CONTROL"), "the title"); carrier.TooFast = true; foreach (var d in carrier.Flying.Where(d => d.Duty.Order == Order.Recall)) d.Home = true; Step(); Must(Has("TOO FAST FOR RECOVERY: SLOW TO 300KT"), "says when she is too fast for those on their way home");
        Walk(row.transform, (-505, 0, 0, 0), 1);
        File.WriteAllText(args[0], $"<!DOCTYPE html><meta charset=utf-8><style>body{{margin:0;background:#0b1a26}}</style><svg xmlns='http://www.w3.org/2000/svg' width=480 height=960 viewBox='-975 -490 480 1000'>{svg}</svg>"); Console.WriteLine($"{bad} bad"); return bad;
    }
}
