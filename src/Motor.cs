using System;
using UnityEngine;

namespace ArsenalBirdTest;

// One of her eight engines: turns its two propellers, and charges the capacitor while the shield is down.
internal sealed class Motor : MonoBehaviour, IEngine, IThrustSource
{
	public UnitPart part;
	public Transform[] blades;
	public float share, turns; // of all her power; degrees a second at full speed
	public Shield shield;
	public Flight flight;

	/// <summary>m to starboard.</summary>
	public float Out;

	private float spin = 1f;
	private bool was = true;

	public event Action OnEngineDisable;
	public event Action OnEngineDamage;

	internal bool Runs => part != null && !part.IsDetached() && part.hitPoints > 0f && part.parentUnit is Aircraft { disabled: false, Ignition: true };

	private void Awake()
	{
		var ship = (Aircraft)part.parentUnit;
		ship.engines.Add(this);
		ship.engineStates.Add(this);
	}

	private void Start() => part.parentUnit.AddIRSource(new IRSource(transform, 0.2f + share, false)); // for missiles that go after heat

	private void Update()
	{
		if (was != Runs)
		{
			was = Runs;
			OnEngineDamage?.Invoke();
			if (!was) OnEngineDisable?.Invoke();
		}
		spin = Mathf.MoveTowards(spin, Runs ? 1f : 0f, Time.deltaTime / 8f);
		if (spin <= 0f) return;
		var by = turns * spin * (0.85f + 0.15f * Mathf.Clamp01(flight.Power)) * Time.deltaTime;
		for (var i = 0; i < blades.Length; i++) blades[i].Rotate(0f, 0f, i == 0 == Out > 0f ? -by : by, Space.Self); // one against the other, port the mirror of starboard; art/skin.py bends the blades to match
	}

	public float GetThrust() => Runs ? GetMaxThrust() * Mathf.Clamp01(flight.Power) : 0f;

	public float GetMaxThrust() => share * Flight.Thrust;

	// The capacitor takes its charge from this.
	public float GetRPM() => Runs && !shield.Up ? 100f * share : 0f;

	public float GetRPMRatio() => Runs ? 0.5f + 0.4f * Mathf.Clamp01(flight.Power) : 0f; // the game takes the sound from it

	public void SetCockpitSounds(bool useInteriorSound) { }
}
