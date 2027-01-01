using System;
using System.Collections.Generic;
using System.Linq;
using Mirage;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ArsenalBirdTest;

// What she carries: the game's drones and its big laser, with the numbers here.
// Nothing else is offered them: they are registered after BOTE Custom has looked for weapons to share out.
internal static class Arsenal
{
	internal static readonly List<WeaponMount> Mounts = new();
	private static readonly Dictionary<WeaponMount, (string Name, int Ammo)> labels = new();
	internal static Transform Holder;

	public static void Register(Encyclopedia encyclopedia)
	{
		foreach (var mount in Mounts)
		{
			if (Encyclopedia.WeaponLookup.TryGetValue(mount.jsonKey, out var known))
			{
				if (known != mount) Plugin.Log.LogError($"Two weapons are both called {mount.jsonKey}: a ship that carries the second can't be sent to its player");
				continue;
			}
			mount.Initialize();
			(mount.mountName, mount.ammo) = labels[mount]; // the game works out its own, which are wrong for launchers
			encyclopedia.weaponMounts.Add(mount);
			Encyclopedia.WeaponLookup.Add(mount.jsonKey, mount);
			Ship.Number(encyclopedia, mount);
		}
	}

	private static WeaponMount Done(WeaponMount mount, WeaponInfo info, string description, string label, int ammo)
	{
		mount.info = info;
		mount.description = description;
		Mounts.Add(mount);
		labels[mount] = (label, ammo);
		return mount;
	}

	private static WeaponInfo Named(WeaponInfo like, string key, string name, string shortName, string description)
	{
		var info = Model.Keep(Object.Instantiate(like), key + "_info");
		info.weaponName = name;
		info.shortName = shortName;
		info.description = description;
		return info;
	}

	// ---- drones

	// Each group of bays holds one kind. The drones and what they carry are the game's own, taken from what the C-75 Mercator drops; how they leave her is in Carrier.cs.
	private static readonly (string Key, string From, string Name, string Short, string Tag, string Text)[] kits =
	{
		("arsenalbird_a2a", "UCAV1_internal_A2A", "Q-4D Hammerhead (A2A)", "Q-4D A2A", "AIR", "Combat drones armed with air-to-air missiles. They look for targets on their own, come back to her when they are out of missiles or fuel, and are rearmed aboard."),
		("arsenalbird_a2g", "UCAV1_internal_A2G", "Q-4D Hammerhead (A2G)", "Q-4D A2G", "GND", "Combat drones armed with air-to-ground missiles. They look for targets on their own, come back to her when they are out of missiles or fuel, and are rearmed aboard."),
		("arsenalbird_gun", "mako_internal_gun", "Q-7A Mako (GUN)", "Q-7A GUN", "GUN", "Small combat drones armed with a 27mm cannon and four IRM-S1. They look for targets on their own and attack them from close by, come back to her when they are out of ammunition or fuel, and are rearmed aboard."),
		("arsenalbird_sea", "barracuda_internal_ship", "Q-8A Barracuda (SEA)", "Q-8A SEA", "SEA", "Heavy strike drones armed with anti-ship missiles. They look for targets on their own, come back to her when they are out of missiles or fuel, and are rearmed aboard."),
		("arsenalbird_strike", "barracuda_internal_ground", "Q-8A Barracuda (STK)", "Q-8A STK", "STK", "Heavy strike drones armed with air-to-ground missiles. They look for targets on their own, come back to her when they are out of missiles or fuel, and are rearmed aboard."),
		("arsenalbird_guard", "skate_internal_escort", "Q-9A Skate (DEF)", "Q-9A DEF", "DEF", "Unarmed escort drones with a laser that shoots down incoming missiles, a radar jammer and many flares. They circle her, or whatever they are told to escort, and come back when they are low on fuel.")
	};
	private static readonly Dictionary<string, WeaponInfo> kinds = new();

	// All but the Hammerheads come with their own mods, and are offered if those are there.
	private static IEnumerable<(string Key, string From, string Name, string Short, string Tag, string Text)> Offered => kits.Where(k => Encyclopedia.WeaponLookup.ContainsKey(k.From));

	/// <summary>Those of all the kinds there are to choose from.</summary>
	internal static string[] Tags => Offered.Select(k => k.Tag).ToArray();

	/// <summary>What a kind of drone is called on its tube in the drone panel: three letters.</summary>
	internal static string Tag(string kit) => kits.FirstOrDefault(k => k.From == kit).Tag ?? "";

	private static AircraftDefinition shape;
	internal static AircraftDefinition DroneShape => shape != null ? shape : shape = Carrier.Model(kits[0].From);

	/// <summary>Each of the aircraft once.</summary>
	internal static IEnumerable<AircraftDefinition> Shapes => Offered.Select(k => Carrier.Model(k.From)).Distinct();

	internal static bool IsDrone(UnitDefinition definition) => definition == DroneShape || Fit.Knows(definition);

	/// <summary>One that can only escort: it carries nothing that hurts a target.</summary>
	internal static bool Guards(UnitDefinition definition) => Fit.Of(definition).Guards;

	private static readonly Dictionary<int, WeaponMount[]> made = new();

	// All four groups must offer the very same ones: the game only knows the first of those with one name, and can't spawn a ship that carries the other.
	public static WeaponMount[] Drones(int tubes) => made.TryGetValue(tubes, out var mounts) ? mounts : made[tubes] = Offered.Select(kit =>
	{
		var key = $"{kit.Key}_{tubes}";
		var theirs = Encyclopedia.WeaponLookup[kit.From];
		var mount = Model.Keep(Object.Instantiate(theirs), key);
		mount.jsonKey = key;
		mount.Cargo = mount.GearSafety = mount.GroundSafety = mount.sortWeapons = mount.turret = mount.radar = false;
		mount.mass = mount.emptyMass = mount.drag = mount.emptyDrag = mount.RCS = mount.emptyRCS = 0f; // next to nothing on a ship
		mount.prefab = new GameObject(key);
		mount.prefab.transform.SetParent(Holder, false);
		if (!kinds.TryGetValue(kit.Key, out var info))
		{
			info = kinds[kit.Key] = Named(theirs.info, kit.Key, kit.Name, kit.Short, kit.Text);
			info.cargo = info.mountedUnit = info.troops = info.sling = false;
			info.fireInterval = 1.5f;
			info.useWeaponDoors = false;
			info.weaponPrefab = null;
			info.massPerRound = 0f; // so that the game fills no tubes from a supply crate: Spares.cs does what is needed
		}
		for (var i = 0; i < tubes; i++)
		{
			var tube = Model.Child(mount.prefab.transform, "tube" + (i + 1), Vector3.zero, 0).gameObject.AddComponent<DroneTube>();
			(tube.info, tube.ammo, tube.kit, tube.number, tube.priority, tube.Rearmable) = (info, 1, kit.From, i, i, false); // a launch alone needs no supplies
		}
		return Done(mount, info, kit.Text, $"{kit.Name} x{tubes}", tubes);
	}).ToArray();

	// ---- laser

	private const float Reach = 14800f; // m: 8 nm

	// The game's big laser, that otherwise shoots down missiles: against what is on the ground, out of her belly. It runs on the capacitor: a minute from a full one, then bursts of about twenty seconds (Shield.LaserFires).
	public static WeaponMount Laser()
	{
		const string key = "arsenalbird_laser", name = "Ground Attack Laser", text = "A high-energy laser under the hull for targets on land and at sea. It draws its power from the capacitor that also feeds the shield.";
		var theirs = Encyclopedia.WeaponLookup["laser_CargoJet1"];
		var mount = Model.Keep(Object.Instantiate(theirs), key);
		mount.jsonKey = key;
		mount.mass = mount.emptyMass = mount.drag = mount.emptyDrag = mount.RCS = mount.emptyRCS = 0f;
		mount.prefab = Object.Instantiate(theirs.prefab, Holder);
		mount.prefab.name = key;
		var info = Named(theirs.info, key, name, "LASER", text);
		info.targetRequirements.maxRange = Reach;
		info.effectiveness = new RoleIdentity { antiSurface = 1f };
		info.armorTierEffectiveness = 10f;

		var prefab = mount.prefab.transform;
		Object.DestroyImmediate(prefab.GetComponent<ColorableMount>());
		Object.DestroyImmediate(prefab.GetComponentInChildren<SphereCollider>(true));
		var laser = prefab.GetComponentInChildren<Laser>(true);
		foreach (var shows in prefab.GetComponentsInChildren<MeshRenderer>(true).Where(r => r != laser.beamRenderer).ToArray())
		{
			Object.DestroyImmediate(shows.GetComponent<MeshFilter>());
			Object.DestroyImmediate(shows);
		}
		laser.info = info;
		(laser.power, laser.minCharge, laser.fireDamage, laser.blastDamage, laser.nearClip) = (5000f, 0.15f * Shield.Full, 2000f, 1500f, 6f * Ship.Scale); // kW, kJ, a second, a second, m: outside its ball
		// The game counts the distance twice for all but missiles.
		laser.damageAtRange = new AnimationCurve(new Keyframe(0f, 1f, 0f, 0f), new Keyframe(2f * Reach, 1f, 0f, 0f), new Keyframe(2.2f * Reach, 0f, 0f, 0f));
		laser.considerAirDensity = false;
		laser.color = new Color(0.62f, 0.2f, 1f) * laser.color.maxColorComponent;
		laser.beamRenderer.transform.localScale = Vector3.Scale(laser.beamRenderer.transform.localScale, new Vector3(4f, 4f, 1f));

		var turret = prefab.GetComponentInChildren<Turret>(true);
		turret.transform.localPosition = laser.transform.localPosition = Vector3.zero;
		turret.alignmentType = Turret.AlignmentType.upright;
		(turret.traverseRate, turret.elevationRate, turret.minElevation, turret.maxElevation) = (60f, 40f, -90f, 0f);
		var down = new GameObject("Looks down").transform;
		down.SetParent(prefab, false);
		down.localRotation = Quaternion.Euler(90f, 0f, 0f);
		(turret.firingCones[0].transform, turret.firingCones[0].coneAngle) = (down, 88f);
		return Done(mount, info, text, name, 1);
	}
}
