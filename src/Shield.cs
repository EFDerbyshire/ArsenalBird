using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ArsenalBirdTest;

// A bubble round the whole of her that stops what comes in from outside. Her captain switches it on; it runs on the capacitor, a full one lasts five minutes, and every hit takes some of that.
// What starts inside gets out, and what was inside already when it came up isn't stopped. The host decides; the others hear of it (Remote.cs).
internal sealed class Shield : MonoBehaviour
{
	internal const float Full = 300000f, Seconds = 300f, Refill = 300f; // kJ, s with nothing hitting it, s from empty with all engines
	private const float Least = 0.25f; // of a full capacitor, to switch it on
	private const float LaserStops = Least, LaserStarts = 0.6f; // of a full capacitor: what it leaves for the shield; the game's own gunners look at 0.6 too
	private const float PerDamage = 0.25f; // kJ for each point of a round's damage
	private const float Grows = 1.2f, Lingers = 1f; // s; s for which what brought it down still does her no harm
	private static readonly Vector3 centre = new Vector3(0f, 20f, 0f) * Ship.Scale, size = new Vector3(345f, 120f, 345f) * Ship.Scale; // m, half
	private static readonly Color blue = new(0.35f, 0.7f, 1f);

	internal static readonly List<Shield> All = new();

	public Aircraft ship;
	public PowerSupply store;

	internal bool Up { get; private set; }

	private Carrier carrier;
	private Transform shown;
	private Material skin, rim;
	private float grown, flash, dropped = -99f, nextTell, asked;
	private byte hits;

	private void Awake()
	{
		carrier = GetComponent<Carrier>();
		carrier.shield = this;
		store.AddUser(); // the game shows the charge while something uses it
		All.Add(this);
		ship.onInitialize += () => store.charge = Full; // she starts in the air, with her engines running
	}

	private void OnDestroy()
	{
		All.Remove(this);
		if (shown != null) Destroy(shown.gameObject);
	}

	private bool resting;

	/// <summary>The laser draws on the capacitor even when that gives it no power, and so keeps it empty: once down to what the shield needs it waits for a proper burst.</summary>
	internal bool LaserFires()
	{
		var charge = store.GetCharge();
		if (!resting && charge <= LaserStops)
		{
			resting = true;
			if (ship.IsServer) carrier.Say($"Laser recharging: it fires again at {LaserStarts * 100f:0} % charge");
		}
		else if (charge >= LaserStarts) resting = false;
		return !resting;
	}

	private bool Mine => GameManager.GetLocalAircraft(out var mine) && mine == ship;

	/// <summary>Below 1 inside, above 1 outside.</summary>
	private float Out(Vector3 at)
	{
		var p = transform.InverseTransformPoint(at) - centre;
		return new Vector3(p.x / size.x, p.y / size.y, p.z / size.z).magnitude;
	}

	/// <summary>A blast there does her no harm.</summary>
	internal bool Stops(Vector3 blast) => (Up || Time.timeSinceLevelLoad < dropped + Lingers) && Out(blast) > 0.95f;

	/// <summary>Something that flies crosses it from outside in the next moment.</summary>
	private bool Crosses(Vector3 at, Vector3 velocity, float dt) => Out(at) >= 1f && Out(at + (velocity - ship.rb.linearVelocity) * dt) < 1f;

	// ---- switching

	/// <summary>By her captain.</summary>
	internal void Toggle()
	{
		if (Time.unscaledTime < asked + 0.5f) return;
		asked = Time.unscaledTime;
		if (!Up && store.GetCharge() < Least) { carrier.Say($"Not enough charge for the shield: {store.GetCharge() * 100f:0} %, it needs {Least * 100f:0} %"); return; }
		if (ship.IsServer) Switch(!Up);
		else carrier.AskShield(!Up);
	}

	/// <summary>On the host.</summary>
	internal void Switch(bool up)
	{
		if (up == Up || ship.disabled || up && store.GetCharge() < Least) return;
		Set(up);
		carrier.Say(up ? "Shield up" : "Shield down");
		Tell();
	}

	private void Set(bool up)
	{
		if (Up && !up) dropped = Time.timeSinceLevelLoad;
		Up = up;
		store.enabled = true;
	}

	private void Tell()
	{
		nextTell = Time.timeSinceLevelLoad + 0.4f;
		carrier.TellShield(Up, store.charge, hits);
	}

	/// <summary>On the other players' machines.</summary>
	internal void Learn(bool up, float charge, byte count)
	{
		if (up != Up) Set(up);
		if (count != hits) flash = 1f;
		hits = count;
		if (Mathf.Abs(charge - store.charge) > 0.02f * Full) (store.charge, store.enabled) = (charge, true);
	}

	// ---- hits

	/// <summary>On the host: takes this much out of the capacitor.</summary>
	internal void Hit(float energy)
	{
		flash = 1f;
		hits++;
		if (!ship.IsServer) return;
		(store.charge, store.enabled) = (Mathf.Max(store.charge - energy, 0f), true);
		if (store.charge <= 0f) Fail();
	}

	private void Fail()
	{
		if (!Up) return;
		Set(false);
		carrier.Say("The capacitor is empty: the shield is down");
		Tell();
	}

	private void FixedUpdate()
	{
		if (!ship.networked || !ship.IsServer) return;
		if (ship.disabled && Up) Set(false);
		if (Time.timeSinceLevelLoad >= nextTell) Tell();
		if (!Up) return;
		(store.charge, store.enabled) = (Mathf.Max(store.charge - Full / Seconds * Time.fixedDeltaTime, 0f), true);
		if (store.charge <= 0f) { Fail(); return; }
		for (var i = UnitRegistry.allUnits.Count - 1; i >= 0 && Up; i--)
		{
			if (UnitRegistry.allUnits[i] is not Missile { disabled: false } missile || missile.rb == null || Hers(missile.owner)) continue;
			var at = missile.transform.position;
			if (!Crosses(at, missile.rb.linearVelocity, Time.fixedDeltaTime * 1.5f)) continue;
			missile.Detonate((at - transform.TransformPoint(centre)).normalized, false, false);
			Hit(missile.GetYield() * Plugin.PerKilogram.Value);
		}
	}

	private bool Hers(Unit unit) => unit == ship || unit is Aircraft craft && Carrier.Of(craft) is { } drone && drone.Carrier == carrier;

	/// <summary>A round on its way in ends here.</summary>
	internal bool Catches(BulletSim.Bullet round, WeaponInfo info, float dt)
	{
		if (!Up || !Crosses(round.position.ToLocalPosition(), round.velocity, dt)) return false;
		Hit((info.pierceDamage + info.blastDamage) * PerDamage);
		return true;
	}

	/// <summary>A laser from outside: fire without a blast.</summary>
	internal bool Dulls(float damage, PersistentID dealer)
	{
		if (!Up || !UnitRegistry.TryGetUnit(dealer, out var from) || from == null || Out(from.transform.position) < 1f) return false;
		Hit(damage * PerDamage);
		return true;
	}

	// ---- how it looks

	private void Update()
	{
		if (!ship.networked) return; // the small one in the menu
		if (Mine && Input.GetKeyDown(Plugin.ShieldKey.Value) && !Typing()) Toggle();
		grown = Mathf.MoveTowards(grown, Up ? 1f : 0f, Time.deltaTime / Grows);
		flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 2.5f);
		if (grown <= 0f)
		{
			if (shown != null && shown.gameObject.activeSelf) shown.gameObject.SetActive(false);
			return;
		}
		if (shown == null) Draw();
		if (!shown.gameObject.activeSelf) shown.gameObject.SetActive(true);
		var by = Mathf.SmoothStep(0f, 1f, grown);
		shown.localScale = Vector3.Scale(size, new Vector3(by, by * by, by) + Vector3.one * 0.02f);
		Tint(skin, 0.16f * by + 0.35f * flash);
		Tint(rim, 0.75f + 0.25f * flash);
	}

	private static bool Typing() => UnityEngine.EventSystems.EventSystem.current is { } events && events != null && events.currentSelectedGameObject != null && events.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>() != null;

	private static void Tint(Material what, float alpha)
	{
		foreach (var name in new[] { "_BaseColor", "_Color" })
			if (what.HasProperty(name)) what.SetColor(name, new Color(blue.r, blue.g, blue.b, Mathf.Clamp01(alpha)));
	}

	// A dome above and one below, of hexagonal cells, seen from both sides, with a bright ring where they meet.
	private void Draw()
	{
		shown = Model.Child(transform, "Shield", centre, gameObject.layer);
		(skin, rim) = (Markings.Clear("Shield", Cells()), Markings.Clear("Shield ring", Texture2D.whiteTexture));
		const int around = 72, up = 28;
		var (points, on, faces) = (new List<Vector3>(), new List<Vector2>(), new List<int>());
		for (var j = 0; j <= up; j++)
			for (var i = 0; i <= around; i++)
			{
				float a = 2f * Mathf.PI * i / around, b = Mathf.PI * (j / (float)up - 0.5f);
				var p = new Vector3(Mathf.Cos(b) * Mathf.Cos(a), Mathf.Sin(b), Mathf.Cos(b) * Mathf.Sin(a));
				points.Add(p);
				// From above, but wider towards the edge, so that the cells don't get stretched where it is steep.
				var flat = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (Mathf.Acos(Mathf.Clamp01(Mathf.Abs(p.y))) / (Mathf.PI / 2f));
				on.Add(flat * (14f * Ship.Scale));
			}
		for (var j = 0; j < up; j++)
			for (var i = 0; i < around; i++)
			{
				int p = j * (around + 1) + i, q = p + around + 1;
				faces.AddRange(new[] { p, q, p + 1, p + 1, q, q + 1, p, p + 1, q, p + 1, q + 1, q });
			}
		Piece("Dome", skin, points, on, faces);
		(points, on, faces) = (new(), new(), new());
		for (var i = 0; i <= around; i++)
		{
			float a = 2f * Mathf.PI * i / around;
			foreach (var (r, y) in new[] { (0.985f, 0f), (1.005f, 0.012f), (1.005f, -0.012f) }) { points.Add(new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a))); on.Add(Vector2.zero); }
			if (i == around) break;
			foreach (var (m, n) in new[] { (0, 1), (1, 2), (2, 0) })
			{
				int p = i * 3 + m, q = i * 3 + n;
				faces.AddRange(new[] { p, q, p + 3, q, q + 3, p + 3, p, p + 3, q, q, p + 3, q + 3 });
			}
		}
		Piece("Ring", rim, points, on, faces);
	}

	private void Piece(string name, Material paint, List<Vector3> points, List<Vector2> on, List<int> faces)
	{
		var mesh = new Mesh { name = name };
		mesh.SetVertices(points);
		mesh.SetNormals(points.Select(p => p.normalized).ToList());
		mesh.SetUVs(0, on);
		mesh.SetTriangles(faces, 0);
		mesh.RecalculateBounds();
		var piece = Model.Child(shown, name, Vector3.zero, gameObject.layer).gameObject;
		piece.AddComponent<MeshFilter>().sharedMesh = mesh;
		var its = piece.AddComponent<MeshRenderer>();
		(its.sharedMaterial, its.shadowCastingMode, its.receiveShadows) = (paint, UnityEngine.Rendering.ShadowCastingMode.Off, false);
	}

	private static Texture2D cells;

	// One tile of a honeycomb, faint in the cells and clear at their edges.
	private static Texture2D Cells()
	{
		if (cells != null) return cells;
		const int wide = 128, high = 222; // 1 to the root of 3
		cells = Model.Keep(new Texture2D(wide, high, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 }, "Shield cells");
		var colours = new Color32[wide * high];
		for (var y = 0; y < high; y++)
			for (var x = 0; x < wide; x++)
			{
				float u = (x + 0.5f) / wide, v = (y + 0.5f) / high * 1.7320508f, edge = 0f;
				foreach (var (cx, cy) in new[] { (0f, 0f), (1f, 0f), (0f, 1.7320508f), (1f, 1.7320508f), (0.5f, 0.8660254f) })
				{
					float dx = Mathf.Abs(u - cx), dy = Mathf.Abs(v - cy), d = Mathf.Max(dx, dx * 0.5f + dy * 0.8660254f); // 0.5 on the edge of the cell
					if (d <= 0.5f) edge = Mathf.InverseLerp(0.42f, 0.49f, d);
				}
				colours[y * wide + x] = new Color32(255, 255, 255, (byte)Mathf.Lerp(70f, 255f, edge));
			}
		cells.SetPixels32(colours);
		cells.Apply(true, true);
		return cells;
	}
}

[HarmonyPatch]
internal static class ShieldPatches
{
	private static Vector3? blast; // where the blast is that is being worked out

	[HarmonyPatch(typeof(DamageEffects), nameof(DamageEffects.BlastFrag))]
	[HarmonyPrefix]
	private static void Blast(Vector3 __1, out Vector3? __state) => (__state, blast) = (blast, __1);

	[HarmonyPatch(typeof(DamageEffects), nameof(DamageEffects.BlastFrag))]
	[HarmonyFinalizer]
	private static void BlastOver(Vector3? __state) => blast = __state;

	[HarmonyPatch(typeof(DamageEffects), nameof(DamageEffects.ArmorPenetrate))]
	[HarmonyPrefix]
	private static void Jet(Vector3 __0, out Vector3? __state) => (__state, blast) = (blast, __0);

	[HarmonyPatch(typeof(DamageEffects), nameof(DamageEffects.ArmorPenetrate))]
	[HarmonyFinalizer]
	private static void JetOver(Vector3? __state) => blast = __state;

	private static Shield Of(UnitPart part) => Shield.All.Count == 0 || !Ship.Is(part.parentUnit) ? null : Shield.All.FirstOrDefault(s => s.ship == part.parentUnit);

	[HarmonyPatch(typeof(UnitPart), nameof(UnitPart.TakeDamage))]
	[HarmonyPrefix]
	private static bool Harm(UnitPart __instance, float __0, float __1, float __3, float __4, PersistentID __5)
	{
		if (Of(__instance) is not { } shield) return true;
		if (blast is { } at) return !shield.Stops(at);
		return __0 > 0f || __4 > 0f || __3 <= 0f || !shield.Dulls(__1 + __3, __5);
	}

	[HarmonyPatch(typeof(AeroPart), nameof(AeroPart.TakeShockwave))]
	[HarmonyPrefix]
	private static bool Shock(AeroPart __instance, Vector3 __0) => Of(__instance) is not { } shield || !shield.Stops(__0);

	// For every round in the air: quick when no shield is up.
	[HarmonyPatch(typeof(BulletSim.Bullet), nameof(BulletSim.Bullet.TrajectoryTrace))]
	[HarmonyPrefix]
	private static bool Round(BulletSim.Bullet __instance, Transform muzzle, WeaponInfo info, float deltaTime)
	{
		if (muzzle != null) return true;
		foreach (var shield in Shield.All)
		{
			if (!shield.Up || !shield.Catches(__instance, info, deltaTime * 1.5f)) continue;
			(__instance.active, __instance.impacted) = (false, true); // the game takes it away in the next step
			return false;
		}
		return true;
	}
}

// "Shield" in the radial menu.
internal sealed class ShieldSwitch : MenuAction
{
	public static ShieldSwitch Make() => New<ShieldSwitch>("arsenalbird_shield", "Shield", "shield-icon.png");

	public override bool Allowed(Aircraft aircraft) => Ship.Is(aircraft) && (aircraft.IsServer || aircraft.HasAuthority);

	public override void Trigger(Aircraft aircraft) => aircraft.GetComponent<Shield>().Toggle();
}
