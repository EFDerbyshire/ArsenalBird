using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace ArsenalBirdTest;

// She is one rigid body, moved by Flight.cs. Only she is touched.
[HarmonyPatch]
internal static class Patches
{
	[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.SetComplexPhysics))]
	[HarmonyPrefix]
	private static bool OneBody(Aircraft __instance)
	{
		if (!Ship.Is(__instance)) return true;
		__instance.SetSimplePhysics();
		return false;
	}

	// Her parts feel no air of their own.
	[HarmonyPatch(typeof(AeroPart), nameof(AeroPart.AeroPart_OnInitialize))]
	[HarmonyPrefix]
	private static bool NoAir(AeroPart __instance) => !Ship.Is(__instance.parentUnit);

	// Nor does the game's own flight computer touch her stick: Flight.cs has one.
	[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.FilterInputs))]
	[HarmonyPrefix]
	private static bool OwnComputer(Aircraft __instance) => !Ship.Is(__instance);

	// She has no undercarriage. Lowered in name only, it would lock her weapons.
	[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.SetGear), typeof(bool))]
	[HarmonyPrefix]
	private static void NoGear(Aircraft __instance, ref bool deployed)
	{
		if (Ship.Is(__instance)) deployed = false;
	}

	// She has one paint, her own, and no livery to load.
	[HarmonyPatch(typeof(LiveryBehaviour), nameof(LiveryBehaviour.SetKey))]
	[HarmonyPrefix]
	private static bool Paint(LiveryBehaviour __instance, LiveryKey key) => !Ship.Is(__instance.aircraft) || key.Type != LiveryKey.KeyType.Builtin;

	// The game works out a balance from the simple collision shapes; she turns about her own middle.
	[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.SetSimplePhysics))]
	[HarmonyPostfix]
	private static void BalanceSimple(Aircraft __instance) => Balance(__instance);

	[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.RecalcInertiaTensor))]
	[HarmonyPostfix]
	private static void BalanceAgain(Aircraft __instance) => Balance(__instance);

	private static void Balance(Aircraft ship)
	{
		if (!Ship.Is(ship)) return;
		(ship.rb.mass, ship.rb.centerOfMass, ship.rb.inertiaTensorRotation, ship.rb.inertiaTensor) = (Ship.Mass, Vector3.zero, Quaternion.identity, Ship.Inertia);
	}

	// Not 0, not even as a wreck in the sea: the radar divides by it.
	[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.CheckRadarAlt))]
	[HarmonyPostfix]
	private static void AboveZero(Aircraft __instance)
	{
		if (Ship.Is(__instance)) __instance.radarAlt = Mathf.Max(__instance.radarAlt, 0.01f);
	}

	// The game keeps quiet about a player who stops close to an airbase: brought down beside one, she would be a kill for nobody.
	[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.ServerAfterDisableUnit))]
	[HarmonyPrefix]
	private static bool CountsAsKill(Aircraft __instance)
	{
		if (!Ship.Is(__instance) || __instance.HasEjected()) return true;
		__instance.ReportKilled();
		return false;
	}

	// The game clears a wreck away after 30 s: she needs longer to come down.
	[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.WaitRemoveAircraft))]
	[HarmonyPrefix]
	private static void WreckStays(Aircraft __instance, ref float delay)
	{
		if (Ship.Is(__instance) && delay >= 10f) delay = 150f; // 2 s is a ship handed back, not a wreck
	}

	// Whoever puts her into the world, she starts in the air with her way on. Without a hangar: the other players' machines would put her into it.
	[HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnAircraft))]
	[HarmonyPriority(Priority.First)]
	[HarmonyPrefix]
	private static void InTheAir(GameObject prefab, ref GlobalPosition globalPosition, ref Quaternion rotation, ref Vector3 startingVel, ref Hangar spawningHangar)
	{
		if (!Ship.IsPrefab(prefab)) return;
		rotation = Quaternion.Euler(0f, rotation.eulerAngles.y, 0f);
		globalPosition.y = Mathf.Max(globalPosition.y, 3000f);
		startingVel = rotation * Vector3.forward * Flight.Cruise;
		spawningHangar = null;
	}
}

// The laser under her.
[HarmonyPatch(typeof(Laser))]
internal static class LaserPatches
{
	[HarmonyPatch(nameof(Laser.Fire))]
	[HarmonyPrefix]
	private static bool Rests(Laser __instance) => !Ship.Is(__instance.attachedUnit) || !__instance.attachedUnit.TryGetComponent<Shield>(out var shield) || shield.LaserFires();

	// The game's lasers do nothing to what stands still: buildings, and vehicles that have stopped. Hers does to them what it does to all else.
	[HarmonyPatch(nameof(Laser.FixedUpdate))]
	[HarmonyPrefix]
	private static void Before(Laser __instance, out float __state) => __state = __instance.lastDamageTick;

	[HarmonyPatch(nameof(Laser.FixedUpdate))]
	[HarmonyPostfix]
	private static void Burns(Laser __instance, float __state)
	{
		if (__instance.lastDamageTick == __state || !Ship.Is(__instance.attachedUnit) || __instance.hitTransform == null) return; // that moves on only on the host, when it has hit something
		var struck = __instance.hitTransform.GetComponent<IDamageable>();
		var unit = struck?.GetUnit();
		if (unit == null || (unit.rb != null && !unit.rb.isKinematic)) return;
		var share = __instance.GetTheoreticalEffectiveness(__instance.hitTransform.position.ToGlobalPosition(), false) * __instance.powerRatio * 0.2f;
		struck.TakeDamage(0f, __instance.blastDamage * share, 1f, __instance.fireDamage * share, 0f, __instance.attachedUnit.persistentID);
	}
}

// In the menu where aircraft are picked. No hangar could hold her: any airbase that has one offers her, and she appears high above it.
[HarmonyPatch]
internal static class MenuPatches
{
	private const float Small = 0.03f, Above = 3f, Away = 23f; // of her real size; m over the spot; m to the camera

	private static bool Offers(Airbase airbase) => !airbase.disabled && airbase.hangars.Any(h => h != null && !h.Disabled);

	[HarmonyPatch(typeof(Airbase), nameof(Airbase.GetAvailableAircraft))]
	[HarmonyPostfix]
	private static void Listed(Airbase __instance, List<AircraftDefinition> __result)
	{
		if (__result.Count > 0 && Ship.Definition is { } her && !__result.Contains(her)) __result.Add(her);
	}

	[HarmonyPatch(typeof(Airbase), nameof(Airbase.CanSpawnAircraft))]
	[HarmonyPostfix]
	private static void Possible(Airbase __instance, AircraftDefinition definition, ref bool __result)
	{
		if (Ship.Definition is { } her && definition == her) __result = Offers(__instance);
	}

	[HarmonyPatch(typeof(Airbase), nameof(Airbase.TrySpawnAircraft))]
	[HarmonyPrefix]
	private static bool Appears(Airbase __instance, Player player, AircraftDefinition definition, LiveryKey livery, Loadout loadout, float fuelLevel, ref Airbase.TrySpawnResult __result)
	{
		if (Ship.Definition is not { } her || definition != her) return true;
		__result = default;
		if (player == null || !__instance.IsServer || !Offers(__instance)) return false; // the AI has no use for her
		var spot = __instance.aircraftSelectionTransform != null ? __instance.aircraftSelectionTransform : __instance.transform;
		var at = spot.GlobalPosition() + Vector3.up * 3000f;
		if (NetworkSceneSingleton<Spawner>.i.SpawnAircraft(player, definition.unitPrefab, loadout, fuelLevel, livery, at, spot.rotation, Vector3.zero, null, player.HQ, null, 1f, 0.5f) == null) return false;
		player.FlyOwnedAirframe(definition);
		__result = new Airbase.TrySpawnResult(true, null, false);
		return false;
	}

	// The menu shows a small one, held over the spot where the others stand.
	[HarmonyPatch(typeof(AircraftSelectionMenu), nameof(AircraftSelectionMenu.SpawnPreview))]
	[HarmonyPostfix]
	private static void Shown(AircraftSelectionMenu __instance)
	{
		var her = __instance.previewAircraft;
		if (!Ship.Is(her) || her.networked || her.TryGetComponent<Held>(out _)) return;
		her.rb.isKinematic = true;
		her.rb.interpolation = RigidbodyInterpolation.None;
		her.transform.localScale = Vector3.one * Small;
		her.gameObject.AddComponent<Held>().On = __instance.airbase.aircraftSelectionTransform;
		SceneSingleton<CameraStateManager>.i.selectionState.viewDistance = Away;
	}

	private sealed class Held : MonoBehaviour
	{
		public Transform On;

		private void LateUpdate()
		{
			if (On != null) transform.SetPositionAndRotation(On.position + Vector3.up * Above, On.rotation);
		}
	}
}

// The game goes through a station's launchers once, one after the other; ours fill up again. So: the tube it was told, or the first that can fire.
[HarmonyPatch(typeof(WeaponStation), nameof(WeaponStation.LaunchMount))]
internal static class TubePatch
{
	// Not a place to aim at: which of the station's tubes is to fire. The game sends it to everyone with the launch, so all see the same one open.
	private const float Named = -31337f;

	internal static GlobalPosition Name(int tube) => new(tube, Named, 0f);

	private static bool Prefix(WeaponStation __instance, GlobalPosition aimpoint)
	{
		if (__instance.Weapons.Count == 0 || __instance.Weapons[0] is not DroneTube) return true;
		var next = aimpoint.y == Named ? (int)aimpoint.x : -1;
		if (next < 0 || next >= __instance.Weapons.Count || __instance.Weapons[next] is not DroneTube { CanFire: true }) next = __instance.Weapons.FindIndex(w => w is DroneTube { CanFire: true });
		if (next < 0) return false;
		__instance.weaponIndex = next;
		return true;
	}
}

// While a drone is led away from its cell or up to it, it stays one body; the game would take it apart near the camera.
[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.SetComplexPhysics))]
internal static class LedPatch
{
	private static bool Prefix(Aircraft __instance) => !Carrier.Led.Contains(__instance);
}
