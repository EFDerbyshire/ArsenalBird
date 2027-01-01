using System.IO;

namespace ArsenalBirdTest;

internal enum Does : byte { Leaves, Returns, Attacks, Other }

/// <summary>What the panel and the map show of a drone that is out. The host reads it off the drone; a guest aboard the ship has it from the host (Remote.cs).</summary>
internal sealed class Report
{
	public Does Does;
	public Unit Prey; // whom it attacks
	public int Left, Full; // rounds
	public float Fuel;

	public static Report Of(Drone drone)
	{
		var state = drone.Craft.pilots[0].currentState;
		var its = new Report { Fuel = drone.Craft.GetFuelLevel(), Does = state switch { null or Launching => Does.Leaves, Returning => Does.Returns, AIPilotCombatModes { currentTarget: { disabled: false } } => Does.Attacks, _ => Does.Other } };
		if (its.Does == Does.Attacks) its.Prey = ((AIPilotCombatModes)state).currentTarget;
		foreach (var station in drone.Craft.weaponStations) (its.Left, its.Full) = (its.Left + station.Ammo, its.Full + station.FullAmmo);
		return its;
	}
}
