using System;
using System.Collections.Generic;
using System.Linq;
using Mirage;
using NuclearOption.SavedMission;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ArsenalBirdTest;

// Builds her from the game's Ifrit: its cockpit, instruments, radar and countermeasures stay, the airframe and weapons are replaced, and Flight.cs moves her.
// Coordinates: metres, nose along +z, starboard +x, her own middle at the origin; the ship's and the model's are the same.
internal static class Ship
{
	private const string Key = "ArsenalBirdTest", DonorKey = "Multirole1", Title = "Arsenal Bird (Test)";
	internal const float Span = 1097.28f, Scale = Span / 600f; // m: 3,600 ft; art/build.py draws her as wide as this says
	internal const float Mass = 8.0e6f * Scale * Scale;
	internal static readonly Vector3 Inertia = new Vector3(9e9f, 9e10f, 8e10f) * (Scale * Scale * Scale * Scale); // only what hits her feels it: Flight.cs sets how she moves
	private static readonly string[] Wings = { "Inner starboard", "Inner port", "Mid starboard", "Mid port", "Outer starboard", "Outer port" };
	internal const int Bearable = 1; // of those she can lose and still fly

	private static AircraftDefinition definition;

	internal static AircraftDefinition Definition => definition;

	public static bool Is(Unit unit) => definition != null && unit != null && unit.definition == definition;

	internal static bool IsPrefab(GameObject prefab) => definition != null && prefab == definition.unitPrefab;

	public static void Register(Encyclopedia encyclopedia)
	{
		if (definition == null) return;
		Arsenal.Register(encyclopedia);
		if (Encyclopedia.Lookup.ContainsKey(Key)) return;
		definition.CacheMass();
		encyclopedia.aircraft.Add(definition);
		Encyclopedia.Lookup.Add(Key, definition);
		Number(encyclopedia, definition);
	}

	internal static void Number(Encyclopedia encyclopedia, INetworkDefinition entry)
	{
		entry.LookupIndex = encyclopedia.IndexLookup.Count;
		encyclopedia.IndexLookup.Add(entry);
	}

	public static void Build()
	{
		var donor = (AircraftDefinition)Encyclopedia.Lookup[DonorKey];

		// Inactive, so nothing on the template wakes up; the game's own copies spawn active.
		var holderObject = new GameObject("Arsenal bird prefabs");
		holderObject.SetActive(false);
		Object.DontDestroyOnLoad(holderObject);
		var holder = Arsenal.Holder = holderObject.transform;

		var model = new Model();
		var ship = Object.Instantiate(donor.unitPrefab, holder);
		ship.name = Key;
		ship.transform.localPosition = Vector3.zero;
		ship.transform.localRotation = Quaternion.identity;
		ship.GetNetworkIdentity().PrefabHash = StableHash(Key);
		var aircraft = ship.GetComponent<Aircraft>();

		var parts = BuildHull(ship, model);
		BuildCockpit(ship, parts, model, aircraft);
		BuildLooks(ship, model, parts);
		BuildPower(ship, model, parts, aircraft);
		BuildBays(ship, model, aircraft);
		Try("pulse lasers", () => BuildPulse(ship, parts, aircraft));
		aircraft.weaponManager.hardpointSets = BuildWeapons(ship, model, parts);
		foreach (var prefab in Arsenal.Mounts.Select(m => m.prefab).Prepend(ship)) Try($"reference check of {prefab.name}", () => CheckReferences(prefab));

		definition = Define(donor, ship, aircraft);
		Try("orders in the radial menu", () => MenuAction.Made = new MenuAction[] { Recall.Make(), ShieldSwitch.Make() });
		Plugin.Log.LogInfo($"Arsenal Bird built: {ship.GetComponentsInChildren<UnitPart>(true).Length} parts, {Arsenal.Mounts.Count} weapons of its own");
	}

	/// <summary>So far gone that nothing in it works any more. Nothing of her is ever torn off.</summary>
	internal static bool Gone(UnitPart part) => part == null || part.IsDetached() || part.hitPoints <= 0f;

	/// <summary>Too much of her wings is lost to stay up.</summary>
	internal static bool Falls(Aircraft ship) => ship.partLookup.Count(p => p != null && Wings.Contains(p.name) && Gone(p)) > Bearable;

	// She can do without some things: better a ship that flies than none.
	private static void Try(string what, Action action)
	{
		try
		{
			action();
		}
		catch (Exception e)
		{
			Plugin.Log.LogError($"The Arsenal Bird goes without its {what}: {e}");
		}
	}

	// ---- hull

	private static Dictionary<string, UnitPart> BuildHull(GameObject ship, Model model)
	{
		var root = ship.transform;
		var surface = root.GetComponent<MeshCollider>().sharedMaterial;
		var whole = ship.GetComponent<AeroPart>();
		var aircraft = ship.GetComponent<Aircraft>();

		// Everything but the ship itself hangs on a plain object: a part right under another counts as fixed to it, and could be torn off.
		var frame = Model.Child(root, "Frame", Vector3.zero, ship.layer);
		var bridge = root.Find("fuselage_F/cockpit");
		var tower = bridge.Find("nose");
		bridge.SetParent(frame, true);
		tower.SetParent(frame, true);
		Keep(root, "Frame", "contactSparks");
		Keep(bridge, "pilot", "tacScreen", "cockpit_int");
		Keep(tower, "targetCamForward", "targetCamRear", "landingCamPoint");
		foreach (var old in new[] { root, bridge, tower })
			foreach (var piece in old.GetComponents<Component>().Where(c => c is Collider or MeshRenderer or MeshFilter or LODGroup or SetGlobalParticles or NavLights or VaporEffect).ToArray()) Object.DestroyImmediate(piece);

		var parts = new Dictionary<string, UnitPart> { ["Middle"] = whole, ["Bridge"] = bridge.GetComponent<AeroPart>(), ["Upper tower"] = tower.GetComponent<AeroPart>() };
		(bridge.name, tower.name) = ("Bridge", "Upper tower");
		var shapes = model.Nodes.Where(n => n.Name.StartsWith("COL_")).ToList();
		foreach (var (name, figures) in Model.Table("hull.txt"))
		{
			if (!parts.TryGetValue(name, out var any)) any = parts[name] = Cloner.CopyComponent(whole, Model.Child(frame, name, Vector3.zero, ship.layer).gameObject);
			var part = (AeroPart)any;
			if (name != "Middle") Stand(part.transform, root, new Vector3(Model.Number(figures[0]), Model.Number(figures[1]), Model.Number(figures[2])));
			part.parentUnit = aircraft;
			part.mass = Mass * Model.Number(figures[3]);
			part.criticalPart = name == "Middle"; // the ship itself: when that is destroyed, so is she
			part.structuralThreshold = part.integrityThreshold = -1e6f; // nothing breaks off
			(part.wingArea, part.dragArea, part.streamlining, part.airfoil, part.liftNormal, part.centerOfMass) = (0f, 0f, 0f, -1, null, null); // Flight.cs lifts her
			part.joints = Array.Empty<PartJoint>();
			part.impactDamage = new ImpactDamage(); // Flight.cs does it: the game's own sums need what is switched off here
			part.damageEffects = new List<DamageEffect>();
			part.disintegrationEffects = part.disintegrateObjects = Array.Empty<GameObject>();
			part.damageMaterial = new DamageMaterial { indices = Array.Empty<byte>(), renderers = new List<Renderer>() };
			part.armorProperties = new ArmorProperties
			{
				pierceArmor = 700f, pierceTolerance = 60f, blastArmor = 300f, fireArmor = 20f, fireTolerance = 20f, overpressureLimit = 17f,
				blastTolerance = name switch { "Middle" => 600f, "Stern" => 400f, "Bridge" or "Upper tower" => 200f, _ when name.StartsWith("Engine") => name[^1] < '3' ? 220f : 130f, _ => 300f }
			};
			// The game measures a section's size by its first shape.
			var first = shapes.First(s => s.Name == figures[4]);
			shapes.Remove(first);
			shapes.Insert(0, first);
		}
		foreach (var shape in shapes)
		{
			var on = parts[shape.Section].gameObject;
			model.Solid(on, shape, root.InverseTransformPoint(on.transform.position), surface);
		}
		return parts;
	}

	// Moves a part without what hangs on it.
	private static void Stand(Transform part, Transform root, Vector3 at)
	{
		var hangs = part.Cast<Transform>().ToArray();
		foreach (var child in hangs) child.SetParent(root, true);
		part.SetPositionAndRotation(root.TransformPoint(at), root.rotation);
		foreach (var child in hangs) child.SetParent(part, true);
	}

	// Drops every child that is not named.
	private static void Keep(Transform of, params string[] names)
	{
		foreach (var child in of.Cast<Transform>().Where(c => !names.Contains(c.name)).ToArray()) Object.DestroyImmediate(child.gameObject);
		foreach (var name in names)
			if (of.Find(name) == null) throw new MissingReferenceException($"The Ifrit has no {of.name}/{name}");
	}

	// She is unmanned. The Ifrit's instruments stand on the outside over her nose and show only in the view from there.
	private static void BuildCockpit(GameObject ship, Dictionary<string, UnitPart> parts, Model model, Aircraft aircraft)
	{
		var bridge = parts["Bridge"].transform;
		var shift = ship.transform.TransformPoint(new Vector3(0f, 7f, 58f) * Scale) - aircraft.cockpitViewPoint.position;
		foreach (Transform part in bridge) part.position += shift;
		Object.DestroyImmediate(bridge.Find("cockpit_int/cockpit_int_simple").gameObject);
		var seat = bridge.Find("pilot/EjectionSeat");
		Object.DestroyImmediate(seat.GetComponent<Collider>());
		foreach (var place in new[] { bridge.Find("cockpit_int/joystick"), bridge.Find("cockpit_int/throttle"), seat }) place.GetComponent<Renderer>().enabled = false; // nobody sits there
		aircraft.cockpitRenderers = new[] { bridge.Find("cockpit_int"), bridge.Find("tacScreen") }.Select(t => t.GetComponent<Renderer>()).ToArray();
		foreach (var renderer in aircraft.cockpitRenderers) renderer.enabled = false;
		aircraft.exteriorRenderers = Array.Empty<Renderer>();
		(aircraft.canopies, aircraft.groundEquipment, aircraft.nozzles) = (Array.Empty<Canopy>(), Array.Empty<GameObject>(), Array.Empty<JetNozzle>());

		// What flies her can't be hit: out there a stray round would end it all.
		var pilot = aircraft.pilots[0];
		pilot.skinnedMeshRenderer.sharedMesh = null;
		pilot.category = Pilot.Category.Mechanical; // nobody blacks out or jumps, and the view is a camera's
		pilot.armorProperties = new ArmorProperties { pierceArmor = 1e9f, blastArmor = 1e9f, fireArmor = 1e9f, pierceTolerance = 1f, blastTolerance = 1f, fireTolerance = 1f, overpressureLimit = 1e9f };

		// Everything that looks for something on the ground does it from below, beside the laser.
		var under = model.Find("Laser").Position;
		foreach (var name in new[] { "targetCamForward", "targetCamRear", "landingCamPoint" }) parts["Upper tower"].transform.Find(name).position = ship.transform.TransformPoint(new Vector3(0f, under.y - 6f * Scale, under.z + 7f * Scale));
		foreach (var radar in ship.GetComponentsInChildren<Radar>(true)) (radar.powerDraw, radar.radarCone) = (0f, 0f); // not from the capacitor: she must see without it too; and all round

		// The game wants a tank; hers never leaks and Flight.cs never empties it.
		var tank = ship.GetComponent<FuelTank>();
		tank.leakThreshold = -1e9f;
		(tank.ruptureGMin, tank.ruptureGMax, tank.ignitionGMin, tank.ignitionGMax) = (1e9f, 2e9f, 1e9f, 2e9f);
		(tank.ignitionPierceMin, tank.ignitionPierceMax, tank.ignitionBlastMin, tank.ignitionBlastMax) = (1e9f, 2e9f, 1e9f, 2e9f);

		var flares = ship.GetComponent<FlareEjector>();
		(flares.ammo, flares.ejectionGrouping, flares.flareDoors) = (480, 4, Array.Empty<FlareEjector.FlareDoor>());
		flares.ejectionPoints = new[] { "Engine 1", "Engine 2", "Engine 5", "Engine 6" }.Select(n =>
		{
			var place = Model.Child(parts[n].transform, "Flares", new Vector3(0f, -12f, -10f), ship.layer);
			place.localRotation = Quaternion.LookRotation(new Vector3(0f, -1f, -0.6f));
			return new FlareEjector.EjectionPoint { part = parts[n], transform = place };
		}).ToArray();

		aircraft.controlsFilter.flyByWire.noseGear = null; // the rest: Flight.Tell()
	}

	private static void BuildLooks(GameObject ship, Model model, Dictionary<string, UnitPart> parts)
	{
		var looks = Model.Child(ship.transform, "Looks", Vector3.zero, ship.layer);
		model.Place(looks, null, ship.layer, n => n.Name.StartsWith("COL_"));
		ship.AddComponent<Lamps>();
		var shown = looks.GetComponentsInChildren<Renderer>(true);
		foreach (var node in model.Nodes.Where(n => model.Objects.ContainsKey(n.Name))) model.Objects[node.Name].SetParent(parts[node.Section].transform, true);
		Surfaces.Build(ship.GetComponent<Aircraft>(), model.Objects);
		Flex.Build(ship.GetComponent<Aircraft>(), model, parts);
		shown = shown.Concat(model.Objects.Values.Select(o => o.GetComponent<Renderer>())).Where(r => r != null).Distinct().ToArray(); // the bending skins have new ones
		Object.DestroyImmediate(looks.gameObject);
		var levels = ship.AddComponent<LODGroup>();
		(levels.localReferencePoint, levels.size) = (Vector3.zero, Span);
		levels.SetLODs(new[] { new LOD(0f, shown) });
	}

	// ---- engines, capacitor, shield

	private static void BuildPower(GameObject ship, Model model, Dictionary<string, UnitPart> parts, Aircraft aircraft)
	{
		var propellers = model.Objects.Where(o => o.Key.StartsWith("Propeller")).Select(o => o.Value).ToArray();
		var motors = parts.Where(p => p.Key.StartsWith("Engine")).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p =>
		{
			var motor = p.Value.gameObject.AddComponent<Motor>();
			float x = p.Value.transform.position.x, big = Mathf.Abs(x) < 60f * Scale ? 3f : 1f;
			motor.part = p.Value;
			motor.blades = propellers.Where(b => Mathf.Abs(b.position.x - x) < 5f * Scale).OrderBy(b => b.name, StringComparer.Ordinal).ToArray();
			if (motor.blades.Length != 2) throw new MissingReferenceException($"{p.Key} has {motor.blades.Length} propellers");
			(motor.share, motor.turns, motor.Out) = (big / 12f, big > 1f ? 900f : 1500f, x);
			return motor;
		}).ToArray();
		if (Mathf.Abs(motors.Sum(m => m.share) - 1f) > 0.001f) throw new InvalidOperationException("Her engines don't add up");
		var flight = ship.AddComponent<Flight>();
		(flight.aircraft, flight.motors) = (aircraft, motors);
		// Lift: the middle and the six stretches of the wings, by how big they are.
		flight.wings = Wings.Prepend("Middle").Select(n => parts[n]).ToArray();
		flight.shares = Wings.Select(n => n.StartsWith("Inner") ? 0.15f : n.StartsWith("Mid") ? 0.13f : 0.1f).Prepend(0.24f).ToArray();
		flight.outs = flight.wings.Select(p => p.transform.position.x).ToArray();
		foreach (var motor in motors) motor.flight = flight;

		// The Ifrit's capacitor, with figures of our own.
		var store = aircraft.powerSupply;
		store.powerSources = motors.Select(m => m.gameObject).ToArray();
		(store.maxCharge, store.maxPower, store.chargePerRPM) = (Shield.Full, 5000f, Shield.Full / Shield.Refill / 100f); // all engines together turn 100 times a minute (Motor.cs)
		store.supplyAtCharge = AnimationCurve.Constant(0f, 1f, 1f);
		ship.GetComponentInChildren<Cockpit>(true).engineSources = store.powerSources;

		// Her engines sound like the game's propeller aircraft, only deeper and from further off.
		var like = ((AircraftDefinition)Encyclopedia.Lookup["QuadVTOL1"]).unitPrefab.GetComponent<Aircraft>().distantAudio;
		var sound = Model.Child(ship.transform, "Engine sound", new Vector3(0f, 10f, -30f), ship.layer).gameObject.AddComponent<AudioSource>();
		(sound.clip, sound.loop, sound.playOnAwake, sound.volume, sound.outputAudioMixerGroup, sound.spatialBlend, sound.dopplerLevel) = (like.clip, true, true, 0f, like.outputAudioMixerGroup, 1f, 0.3f);
		(sound.rolloffMode, sound.minDistance, sound.maxDistance) = (like.rolloffMode, Mathf.Max(like.minDistance, 150f), Mathf.Max(like.maxDistance, 8000f));
		if (like.rolloffMode == AudioRolloffMode.Custom) sound.SetCustomCurve(AudioSourceCurveType.CustomRolloff, like.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
		(aircraft.useDirectionalAudio, aircraft.distantAudio) = (false, sound);

		var shield = ship.AddComponent<Shield>();
		(shield.ship, shield.store) = (aircraft, store);
		foreach (var motor in motors) motor.shield = shield;
	}

	private static void BuildBays(GameObject ship, Model model, Aircraft aircraft)
	{
		var bays = Model.Table("bays.txt");
		var carrier = ship.AddComponent<Carrier>();
		carrier.ship = aircraft;
		carrier.openings = Enumerable.Range(1, bays.Count).Select(n => bays[n.ToString()]).Select(f => new Vector3(Model.Number(f[1]), Model.Number(f[2]), Model.Number(f[3]))).ToArray();
		for (var n = 0; n < bays.Count; n++)
			if (bays[(n + 1).ToString()][0] != Carrier.Launchers[n / Carrier.Each]) throw new InvalidOperationException($"Bay {n + 1} is not in {Carrier.Launchers[n / Carrier.Each]}");
	}

	private static void BuildPulse(GameObject ship, Dictionary<string, UnitPart> parts, Aircraft aircraft)
	{
		var spots = Model.Table("pulse.txt").Values.ToArray();
		var like = Encyclopedia.WeaponLookup["laser_CargoJet1"].prefab.GetComponentInChildren<Laser>(true);
		var sound = Model.Child(ship.transform, "Pulse sound", Vector3.zero, ship.layer).gameObject.AddComponent<AudioSource>();
		(sound.clip, sound.playOnAwake, sound.volume, sound.pitch, sound.outputAudioMixerGroup, sound.spatialBlend, sound.dopplerLevel) = (like.fireStart, false, 0.5f, 1.6f, aircraft.distantAudio.outputAudioMixerGroup, 1f, 0f);
		(sound.minDistance, sound.maxDistance) = (60f, 3000f);
		var pulse = ship.AddComponent<Pulse>();
		pulse.ship = aircraft;
		pulse.on = spots.Select(s => parts[s[0]]).ToArray();
		pulse.places = spots.Select(s => new Vector3(Model.Number(s[1]), Model.Number(s[2]), Model.Number(s[3]))).ToArray();
		pulse.above = spots.Select(s => s[4] == "back").ToArray();
		(pulse.like, pulse.colour, pulse.sound) = (like.beamRenderer, new Color(0.62f, 0.2f, 1f) * (like.color.maxColorComponent * 3f), sound);
	}

	private static HardpointSet[] BuildWeapons(GameObject ship, Model model, Dictionary<string, UnitPart> parts)
	{
		var slots = new List<HardpointSet>();
		// The game reads the first option as "empty".
		void Choice(string name, Func<WeaponMount[]> mounts, string place, string section, Vector3 at) => Try(name, () =>
		{
			var on = Model.Child(ship.transform, place, at, ship.layer);
			on.SetParent(parts[section].transform, true);
			slots.Add(new HardpointSet
			{
				name = name,
				SymmetryName = "",
				precludingHardpointSets = new List<byte>(),
				weaponOptions = new WeaponMount[] { null }.Concat(mounts()).ToList(),
				hardpoints = new List<Hardpoint>
				{
					new()
					{
						transform = on,
						part = parts[section],
						bayDoors = Array.Empty<BayDoor>(),
						pylonOptions = Array.Empty<Hardpoint.HardpointPylon>(),
						BuiltInWeapons = Array.Empty<Weapon>(),
						BuiltInTurrets = Array.Empty<Turret>()
					}
				}
			});
		});
		foreach (var section in Carrier.Launchers) // Carrier.cs knows them by the name of the place
			Choice($"{section[..1]}{section[1..].Replace("starboard", "Starboard").Replace("port", "Port")} Drones", () => Arsenal.Drones(Carrier.Each), section, section, parts[section].transform.position);
		Choice("Laser", () => new[] { Arsenal.Laser() }, "Laser place", "Middle", model.Find("Laser").Position);
		return slots.ToArray();
	}

	private static AircraftDefinition Define(AircraftDefinition donor, GameObject ship, Aircraft aircraft)
	{
		var parameters = Model.Keep(Object.Instantiate(donor.aircraftParameters), Key + "_Params");
		parameters.aircraftName = Title;
		// Drones against aircraft in the inner bays, against the ground in the outer ones.
		parameters.DefaultPlayerLoadout = new Loadout
		{
			_mounts = aircraft.weaponManager.hardpointSets.Select(s => new Loadout.InspectorMount { WeaponMount = s.weaponOptions.ElementAtOrDefault(s.name.StartsWith("Mid") ? 2 : 1) }).ToList()
		};
		parameters.liveries = new List<AircraftParameters.Livery> { new() { name = "Grey" } };
		parameters.StandardLoadouts = Array.Empty<StandardLoadout>();
		(parameters.aircraftGLimit, parameters.PIDReferenceAirspeed, parameters.maxSpeed, parameters.cornerSpeed, parameters.takeoffSpeed) = (1.6f, Flight.Cruise, 298f, 150f, 80f);
		(parameters.approachSpeed, parameters.landingSpeed, parameters.shortLandingSpeed, parameters.takeoffDistance, parameters.turningRadius) = (85f, 80f, 80f, 1e5f, 7500f);
		(parameters.cruiseThrottle, parameters.minimumRadarAlt, parameters.levelBias, parameters.DefaultFuelLevel) = (Flight.CruiseThrottle, 400f, 0f, 1f);
		Try("damage display", () =>
		{
			var board = Object.Instantiate(donor.aircraftParameters.StatusDisplay, Arsenal.Holder);
			board.name = Key + "_StatusDisplay";
			Keep(board.transform);
			var display = board.GetComponent<StatusDisplay>();
			display.statusDisplays.Clear();
			display.failureIndicators.Clear();
			(display.aircraftBackground.sprite, display.aircraftBackground.preserveAspect) = (Model.Icon("map-icon.png"), true);
			parameters.StatusDisplay = board;
		});

		var result = Model.Keep(Object.Instantiate(donor), Key);
		result.jsonKey = result.WorkshopTag = Key;
		result.code = "AB-1";
		result.unitName = Title;
		result.description = "A flying wing 3,600 feet across that carries eighty combat drones under its wings, an energy shield and a laser against targets on the ground. The shield runs for five minutes on a full capacitor, and every hit takes some of that.";
		result.unitPrefab = ship;
		result.aircraftParameters = parameters;
		result.spawnOffset = new Vector3(0f, 20f * Scale, 0f);
		result.restRotation = Vector3.zero;
		(result.length, result.width, result.height) = (129f * Scale, Span, 84f * Scale);
		result.mass = Mass;
		result.value = 1500f;
		result.manpower = 0f; // she is unmanned
		// What the AI goes by when it decides whether to shoot and with what.
		(result.typeIdentity.surface, result.typeIdentity.air) = (0f, 1f);
		(result.roleIdentity.antiSurface, result.roleIdentity.antiAir) = (1f, 1f);
		result.radarSize = Encyclopedia.Lookup.Values.OfType<ShipDefinition>().Select(d => d.radarSize).DefaultIfEmpty(1f).Max(); // no stealth here
		result.visibleRange = 40000f;
		result.ShowInEncyclopedia = false; // she would swallow the room it shows its aircraft in
		result.armorTier = 2f; // no more: the AI holds back whatever can't pierce this, and air-to-air missiles reach 3, the game's ship and land missiles 4. Under 2 shells would burst on nearing her middle
		result.damageTolerance = 60f;
		Try("map icon", () => (result.mapIcon, result.mapIconSize) = (Model.Icon("map-icon.png"), 3f));
		(result.aircraftInfo.emptyWeight, result.aircraftInfo.maxWeight, result.aircraftInfo.maxSpeed, result.aircraftInfo.stallSpeed) = (Mass, Mass * 1.2f, 1075f, 235f); // kg, kg, km/h, km/h
		((Unit)aircraft).definition = result;
		return result;
	}

	// Anything that still points at a removed piece of the Ifrit would throw errors in play: name it in the log and clear it.
	private static void CheckReferences(GameObject prefab)
	{
		foreach (var behaviour in prefab.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (behaviour == null) continue;
			var path = $"{behaviour.name}/{behaviour.GetType().Name}";
			Cloner.RemapFields(behaviour, o =>
			{
				if (o != null) return o;
				if (o is not null && o.GetInstanceID() != 0) Plugin.Log.LogWarning($"{path} pointed at something removed, cleared");
				return null;
			}, path);
		}
	}

	internal static int StableHash(string text)
	{
		unchecked
		{
			var hash = (int)2166136261;
			foreach (var c in text) hash = (hash ^ c) * 16777619;
			return hash;
		}
	}
}
