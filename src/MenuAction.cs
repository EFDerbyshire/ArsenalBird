using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ArsenalBirdTest;

// An entry of our own in the game's radial menu. The game asks nobody what an entry does, so its two questions are answered here.
[HarmonyPatch]
internal abstract class MenuAction : RadialMenuAction
{
	internal static MenuAction[] Made = Array.Empty<MenuAction>();

	public abstract bool Allowed(Aircraft aircraft);
	public abstract void Trigger(Aircraft aircraft);

	protected static T New<T>(string key, string name, string icon) where T : MenuAction
	{
		var made = Model.Keep(CreateInstance<T>(), key);
		(made.actionType, made.DisplayName, made.iconSprite) = (ActionType.NavLights, name, Model.Icon(icon)); // the game does nothing with that type
		return made;
	}

	[HarmonyPatch(typeof(RadialMenuAction), nameof(AllowedOnAircraft))]
	[HarmonyPrefix]
	private static bool Asks(RadialMenuAction __instance, Aircraft aircraft, ref bool __result)
	{
		if (__instance is not MenuAction ours) return true;
		__result = ours.Allowed(aircraft);
		return false;
	}

	[HarmonyPatch(typeof(RadialMenuAction), nameof(TriggerAction))]
	[HarmonyPrefix]
	private static bool Does(RadialMenuAction __instance, Aircraft aircraft)
	{
		if (__instance is not MenuAction ours) return true;
		ours.flashAmount = 1f;
		ours.Trigger(aircraft);
		return false;
	}

	// Every time she is taken over the menu is put together afresh from this list.
	[HarmonyPatch(typeof(RadialMenuMain), nameof(RadialMenuMain.SetupMain))]
	[HarmonyPrefix]
	private static void Joins(RadialMenuMain __instance)
	{
		var theirs = __instance.actionsMain;
		if (Made.Length == 0 || theirs.Contains(Made[0])) return;
		foreach (var one in Made) (one.backgroundSprite, one.backgroundColorInactive, one.backgroundColorActive) = (theirs[0].backgroundSprite, theirs[0].backgroundColorInactive, theirs[0].backgroundColorActive);
		__instance.actionsMain = theirs.Concat(Made).ToArray();
	}
}
