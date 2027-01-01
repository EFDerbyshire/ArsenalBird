using System.Collections.Generic;

namespace ArsenalBirdTest;

// Where each drone sticks to the rack of its cell.
internal sealed class Fit
{
	public float Belly; // m below its origin
	public bool Guards; // carries nothing that hurts a target: it escorts, and shoots down missiles on its own

	private static readonly Fit hammerhead = new() { Belly = 0.60f };
	private static readonly Dictionary<string, Fit> others = new()
	{
		["Mako_UCAV"] = new() { Belly = 0.79f },
		["Barracuda_UCAV"] = new() { Belly = 0.69f },
		["Skate_UCAV"] = new() { Belly = 0.39f, Guards = true }
	};

	internal static bool Knows(UnitDefinition drone) => drone != null && others.ContainsKey(drone.jsonKey);

	public static Fit Of(UnitDefinition drone) => Knows(drone) ? others[drone.jsonKey] : hammerhead;
}
