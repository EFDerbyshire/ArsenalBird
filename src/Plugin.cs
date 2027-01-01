using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Blueprinter.Ops;
using HarmonyLib;
using UnityEngine;

namespace ArsenalBirdTest;

// A giant flying drone carrier, flown like any of the game's aircraft. Everything about it is in this one file: take the DLL out and it is gone.
[BepInDependency("com.nikkorap.blueprinter")]
[BepInDependency("com.minec.bote", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("bote.custom", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("shire.mako", BepInDependency.DependencyFlags.SoftDependency)] // more drones, if they are there
[BepInDependency("shire.barracuda", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("shire.droneaircraft", BepInDependency.DependencyFlags.SoftDependency)]
[BepInPlugin("shire.arsenalbirdtest", "Arsenal Bird (Test)", Version)]
public class Plugin : BaseUnityPlugin
{
	internal const string Version = "0.9.2";
	internal static ManualLogSource Log;
	internal static ConfigEntry<float> RearmSeconds, ReplaceSeconds, PerKilogram;
	internal static ConfigEntry<KeyCode> ShieldKey;
	internal static ConfigEntry<bool> PulseLasers;

	private void Awake()
	{
		Log = Logger;
		RearmSeconds = Config.Bind("Drones", "RearmSeconds", 60f, "Seconds from the moment a drone is taken aboard until it can be launched again. Counts for whoever hosts the game.");
		ReplaceSeconds = Config.Bind("Drones", "ReplaceSeconds", 120f, "Seconds it takes to build a new drone for one that was lost. They are built one after the other. Counts for whoever hosts the game.");
		// "Key" was its name in 0.1.0, and an old config file still holds Insert under it.
		ShieldKey = Config.Bind("Shield", "Switch", KeyCode.F7, "Switches the shield on and off. It is also in the radial menu.");
		PerKilogram = Config.Bind("Shield", "ChargePerKilogram", 100f, "What a missile or bomb takes out of the capacitor, in kJ for each kilogram of its yield. A full capacitor holds 300000 kJ. Counts for whoever hosts the game.");
		PulseLasers = Config.Bind("Pulse lasers", "On", true, "Whether her small lasers shoot down missiles that come close. Off leaves everything to the shield. Counts for whoever hosts the game.");
		new Harmony("shire.arsenalbirdtest").PatchAll(typeof(Plugin).Assembly);
	}
}

[HarmonyPatch(typeof(EncyclopediaLoader), nameof(EncyclopediaLoader.Load))]
internal static class LoadPatch
{
	private static bool tried;

	// Last, so the ship's numbers come after everything BOTE and BOTE Custom add.
	[HarmonyAfter("bote.custom")]
	[HarmonyPriority(Priority.Low)]
	private static void Postfix(Encyclopedia encyclopedia)
	{
		try
		{
			if (!tried)
			{
				tried = true;
				Ship.Build();
			}
			Ship.Register(encyclopedia);
		}
		catch (Exception e)
		{
			Plugin.Log.LogError($"Could not add the Arsenal Bird: {e}");
		}
	}
}
