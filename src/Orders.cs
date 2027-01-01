// What a drone may shoot at, by its orders, and which of that it picks. Choosing among them, and the way in through the game's own choice of target, are
// adapted from the C-75 Mothership mod, Flight.cs: Copyright (c) 2026 0reo1, MIT License (LICENSE-C-75-Mothership.txt).
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ArsenalBirdTest;

internal static class Prey
{
	/// <summary>A weapon that can do something to that.</summary>
	public static bool Suits(WeaponInfo weapon, Unit target) =>
		weapon != null && target.definition.GetOpportunity(weapon.effectiveness) > 0.05f && weapon.armorTierEffectiveness >= target.definition.armorTier;

	private static bool Able(WeaponStation station, Unit target, float far)
	{
		if (station.Ammo <= 0 || station.Cargo || !Suits(station.WeaponInfo, target)) return false;
		var needs = station.WeaponInfo.targetRequirements;
		return target.speed <= needs.maxSpeed && target.radarAlt <= needs.maxAltitude && target.radarAlt >= needs.minAltitude * Mathf.Min(far / Mathf.Max(needs.maxRange, 1f), 1f)
			&& (needs.minIR <= 0f || target.HasIRSignature()) && (needs.minRadar <= 0f || target.HasRadarEmission());
	}

	/// <summary>The game's own choice of target (CombatAI.ChooseHQTarget), among those the drone may have.</summary>
	public static CombatAI.TargetSearchResults Choose(Drone drone, List<WeaponStation> stations)
	{
		var craft = drone.Craft;
		if (Arsenal.Guards(craft.definition)) return new CombatAI.TargetSearchResults(null, null, 0f, false, false);
		var hq = craft.NetworkHQ;
		var told = drone.Duty.Order == Order.Attack;
		bool empty = stations.Count == 0, waiting = false;
		float opportunity = 0f, best = 0f, range = 0f;
		Unit target = null;
		WeaponStation with = null;
		var (here, ship) = (craft.GlobalPosition(), drone.Carrier.ship.GlobalPosition());
		var seen = new List<(Unit Unit, TrackingInfo Info, float Far)>();
		foreach (var item in hq.trackingDatabase)
			if (item.Value.TryGetUnit(out var unit) && unit != null && !unit.disabled && unit.NetworkHQ != null && unit.NetworkHQ != hq && drone.Duty.Allows(unit, item.Value.GetPosition(), ship))
				seen.Add((unit, item.Value, FastMath.Distance(item.Value.GetPosition(), here)));
		foreach (var station in stations)
		{
			if (station.Ammo <= 0 || (station.WeaponInfo.energy && craft.GetPowerSupply().GetCharge() < 0.6f)) { empty = true; continue; }
			if (station.Cargo) continue;
			foreach (var (unit, info, far) in seen)
			{
				var found = CombatAI.AnalyzeTarget(station, craft, info, out var enough, 0f, far, 100f);
				waiting |= enough;
				if (told)
				{
					// An order: whatever its own pilot thinks of it, as long as the weapon can do something to it. Those that have enough missiles on their way come last.
					if (!Able(station, unit, far)) continue;
					found = new OpportunityThreat(Mathf.Max(found.opportunity, 0.01f) + (enough ? 100f : 1000f), 0f);
				}
				opportunity = Mathf.Max(opportunity, found.opportunity);
				var score = found.opportunity * (1f + found.threat) / far;
				if (far > station.WeaponInfo.targetRequirements.maxRange * 1.2f) score *= 0.5f;
				if (score > best && (told || hq.IsTargetPositionAccurate(unit, 1000f))) (target, best, with, range) = (unit, score, station, far);
			}
		}
		// Left to itself it may think better of it, as in the game; an order is an order.
		if (!told && target != null && opportunity * craft.bravery * 2f < 0.35f && hq.GetAircraftThreat(target.persistentID) > opportunity * craft.bravery * 2f && range > with.WeaponInfo.targetRequirements.maxRange * 2f)
			(target, opportunity) = (null, 0f);
		return new CombatAI.TargetSearchResults(target, with, opportunity, empty, waiting);
	}
}

[HarmonyPatch(typeof(CombatAI), nameof(CombatAI.ChooseHQTarget))]
internal static class ChoicePatch
{
	private static bool Prefix(Unit searcher, List<WeaponStation> stationList, ref CombatAI.TargetSearchResults __result)
	{
		if (searcher is not Aircraft craft || craft.NetworkHQ == null || Carrier.Of(craft) is not { Duty: { Order: not Order.Free } } drone) return true;
		__result = Prey.Choose(drone, stationList);
		return false;
	}
}

// Once it has a target the game's pilot gives the rest of the salvo to whatever else is within a kilometre. Of that only what the drone may have.
[HarmonyPatch]
internal static class SalvoPatch
{
	private static IEnumerable<MethodBase> TargetMethods()
	{
		yield return AccessTools.Method(typeof(CombatAI), nameof(CombatAI.LookForMissileTargets));
		yield return AccessTools.Method(typeof(CombatAI), nameof(CombatAI.LookForBombingTargets));
	}

	private static void Postfix(Aircraft aircraft, List<Unit> outTargets, ref int __result)
	{
		if (Carrier.Of(aircraft) is not { } drone || drone.Duty.Order == Order.Free) return;
		var ship = drone.Carrier.ship.GlobalPosition();
		if (outTargets.RemoveAll(u => u == null || !drone.Duty.Allows(u, u.GlobalPosition(), ship)) > 0) __result = outTargets.Count;
	}
}

// Flies in a circle: round the ship or whatever else it escorts (beside a jet in a wedge: Wedge.cs), or while there is nothing to hunt, round the place it was told, or round where its target was last seen.
// The circle is flown as the C-75 Mothership mod's EscortPilot.cs does it: Copyright (c) 2026 0reo1, MIT License (LICENSE-C-75-Mothership.txt).
internal sealed partial class Circling : LedPilot
{
	internal const float Radius = 2500f;
	private const float Round = 3000f, Search = 7000f, Cruise = 155f, Hurry = 260f; // m, m, m/s, m/s
	private float trim = 0.55f;
	private bool along;

	public Circling(Drone drone) : base(drone) { }

	public override void EnterState(Pilot pilot)
	{
		base.EnterState(pilot);
		aircraft.weaponManager.ClearTargetList();
	}

	public override void FixedUpdateState(Pilot pilot)
	{
		if (aircraft == null || aircraft.disabled) return;
		if (NoShip) { OnItsOwn(); return; }
		var duty = drone.Duty;
		// Each at its own height; round the ship at heights about her own.
		var height = 460f + 60f * (drone.Number % 40 + (drone.Number > 40 ? 0.5f : 0f));
		var round = Mathf.Max(carrier.ship.radarAlt - 900f, 460f) + 45f * (drone.Number % 40 + (drone.Number > 40 ? 0.5f : 0f));
		if (duty.Placed) Circle(duty.Point, Radius, height);
		else if (duty.Order == Order.Attack && duty.Targets.Count > 0 && duty.Targets[0] != null && aircraft.NetworkHQ.TryGetKnownPosition(duty.Targets[0], out var seen)) Circle(seen, Search, height + 1000f);
		else if (duty.Charge is { } charge)
		{
			if (Beside(charge)) Accompany((Aircraft)charge, Wedge.Spot(drone.Slot, charge.maxRadius), true);
			else Circle(charge.GlobalPosition(), Radius, height + (duty.Flew ? charge.radarAlt : 0f));
		}
		else if (along = carrier.ship.speed > (along ? 115f : 130f)) Accompany(carrier.ship, Wedge.Under(drone.Number), false); // too fast to be circled
		else Circle(carrier.ship.GlobalPosition(), Round, round);
		stateDisplayName = duty.Order == Order.Escort ? $"Escorting {duty.Whom}" : duty.Order == Order.Hold ? "Holding" : "Patrolling";
	}

	private void Circle(GlobalPosition centre, float radius, float height)
	{
		var at = aircraft.GlobalPosition();
		var from = at - centre;
		from.y = 0f;
		var far = from.magnitude;
		var speed = far > 3f * radius ? Hurry : Cruise;
		// Towards a point on the circle some way ahead of it: from outside that is where it joins, on it that turns it along.
		var turn = far > 1.6f * radius ? 75f : Mathf.Clamp(7f * Cruise / radius * Mathf.Rad2Deg, 9f, 35f);
		var aim = centre + Quaternion.Euler(0f, turn, 0f) * (far > 1f ? from / far : Vector3.forward) * radius - at;
		aim.y = 0f;
		aim = aim.normalized * speed + Vector3.up * Mathf.Clamp((height - aircraft.radarAlt) * 0.1f, -25f, 25f);
		trim = Mathf.Clamp(trim + (speed - aircraft.speed) * 0.006f * Time.fixedDeltaTime, 0.2f, 0.95f);
		controlInputs.throttle = Mathf.Clamp01(trim + (speed - aircraft.speed) * 0.05f);
		controlInputs.customAxis1 = 1f;
		controlInputs.brake = 0f;
		aircraft.autopilot.AutoAim((aircraft.transform.position + (aim + Others(aircraft.rb.position)) * 6f).ToGlobalPosition(), aimVelocity: true, ignoreCollisions: false, runwayAlign: false, 0.9f, 120f, followTerrain: false, 0f, Vector3.zero);
	}
}
