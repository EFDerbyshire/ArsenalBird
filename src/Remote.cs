// A ship like this one sailed by a guest: the drones are flown and counted on the host's machine, so the host tells her captain how they are, and the captain's orders go to the host.
// On the guest's machine `flying`, `stock`, `spent` and the rest are filled from the host's word, for the panel and the map to look at. Everything is still decided on the host.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace ArsenalBirdTest;

internal sealed partial class Carrier : IRadio
{
	private enum Word : byte { State, Said, Leaves, Unfit, Order, Again, Shield } // the first four from the host, the next two to it, the last both ways

	private const float Every = 0.5f; // s
	private const int MostTargets = 64;

	private (Berth Berth, float Left, bool Goes)[] told; // by number, from 1; null until the host's first word
	private float heardAt, nextWord, rearms, replaces;
	private Duty asked; // the last order given, for the host's answer to it

	internal bool Guest => !ship.IsServer && ship.HasAuthority;

	/// <summary>Whether there is anything to show, and to lead, on this machine.</summary>
	internal bool Linked => ship.IsServer || told != null;

	/// <summary>Seconds it takes from the start until that is done. The host's settings count.</summary>
	internal float Takes(Berth berth) => berth == Berth.Building ? Guest ? replaces : Plugin.ReplaceSeconds.Value : Guest ? rearms : Plugin.RearmSeconds.Value;

	/// <summary>What the host said of a tube, on the guest's machine.</summary>
	private Berth AsTold(int number, out float left)
	{
		left = 0f;
		if (told == null || number is < 1 or > Tubes) return Berth.None;
		left = Mathf.Max(told[number].Left - (Time.timeSinceLevelLoad - heardAt), 0f);
		return told[number].Berth;
	}

	private static uint Id(Unit unit) => unit == null ? 0 : unit.persistentID.Id;

	private static Unit Find(uint id) => id != 0 && UnitRegistry.TryGetUnit(new PersistentID { Id = id }, out var unit) && unit != null ? unit : null;

	// ---- on the host

	/// <summary>How the drones are, twice a second, to a guest who sails her.</summary>
	private void Tell()
	{
		if (Time.timeSinceLevelLoad < nextWord || !Radio.Guest(ship)) return;
		nextWord = Time.timeSinceLevelLoad + Every;
		Radio.Send(ship, State);
	}

	private void TellSaid(string text) => Radio.Send(ship, to =>
	{
		to.Write((byte)Word.Said);
		to.Write(text);
	});

	/// <summary>The game tells everyone but her captain that a tube fires: it takes for granted that it was the captain who fired it.</summary>
	internal void TellLeaves(DroneTube tube)
	{
		if (Radio.Guest(ship)) Radio.Send(ship, to =>
		{
			to.Write((byte)Word.Leaves);
			to.Write((byte)NumberOf(tube));
		});
	}

	private void State(BinaryWriter to)
	{
		to.Write((byte)Word.State);
		to.Write(Again);
		to.Write(stock);
		to.Write(Plugin.RearmSeconds.Value);
		to.Write(Plugin.ReplaceSeconds.Value);
		var kits = Kits.ToList();
		to.Write((byte)kits.Count);
		foreach (var kit in kits)
		{
			to.Write(kit);
			to.Write((byte)spent.GetValueOrDefault(kit));
		}
		for (var number = 1; number <= Tubes; number++)
		{
			to.Write((byte)At(number, out var left));
			to.Write(left);
			to.Write(WillLaunch(number));
		}
		var drones = flying.Where(d => d.Craft != null && !d.Craft.disabled).ToList();
		to.Write((byte)drones.Count);
		foreach (var drone in drones)
		{
			to.Write((byte)drone.Number);
			to.Write(Id(drone.Craft));
			to.Write((sbyte)kits.IndexOf(drone.Kit));
			to.Write((sbyte)System.Array.IndexOf(launchers, drone.From));
			to.Write((sbyte)System.Array.FindIndex(bays, s => s.Coming.Contains(drone)));
			to.Write(drone.Home);
			Write(to, drone.Duty, 1);
			to.Write((byte)drone.Duty.Lead);
			to.Write(drone.Duty.Flew);
			var report = drone.Report;
			to.Write((byte)report.Does);
			to.Write(Id(report.Prey));
			to.Write((short)report.Left);
			to.Write((short)report.Full);
			to.Write(report.Fuel);
		}
	}

	private static void Write(BinaryWriter to, Duty duty, int most)
	{
		to.Write((byte)duty.Order);
		to.Write(duty.There);
		to.Write(duty.Point.x);
		to.Write(duty.Point.y);
		to.Write(duty.Point.z);
		to.Write(Id(duty.Guard));
		var targets = duty.Targets.Where(t => t != null).Take(most).ToList();
		to.Write((byte)targets.Count);
		foreach (var target in targets) to.Write(Id(target));
	}

	/// <summary>guards: whether it was to escort some unit, which may be gone by now.</summary>
	private static Duty Read(BinaryReader from, out bool guards)
	{
		var duty = new Duty { Order = (Order)from.ReadByte(), There = from.ReadBoolean(), Point = new GlobalPosition(from.ReadSingle(), from.ReadSingle(), from.ReadSingle()) };
		var guard = from.ReadUInt32();
		guards = guard != 0;
		duty.Guard = Find(guard);
		for (int i = 0, count = from.ReadByte(); i < count; i++)
			if (Find(from.ReadUInt32()) is { } target) duty.Targets.Add(target);
		return duty;
	}

	private void Obey(BinaryReader from)
	{
		var numbers = from.ReadBytes(from.ReadByte()).Select(n => (int)n).Distinct().ToList();
		var duty = Read(from, out var guards);
		if (duty.Order is not (Order.Hunt or Order.Attack or Order.Escort or Order.Hold or Order.Recall) || !float.IsFinite(duty.Point.x + duty.Point.y + duty.Point.z)) return;
		duty.Targets.RemoveAll(t => t.disabled || t.NetworkHQ == null || t.NetworkHQ == ship.NetworkHQ);
		if (duty.Order == Order.Escort && guards)
		{
			if (duty.Guard == null || duty.Guard.disabled || duty.Guard.NetworkHQ != ship.NetworkHQ)
			{
				Say("The unit they were to escort is gone");
				return;
			}
			if (duty.Guard is Aircraft craft && Of(craft) is { } lead && lead.Carrier == this) duty.Lead = lead.Number;
		}
		var unfit = Give(duty, numbers);
		if (unfit.Count > 0) Radio.Send(ship, to =>
		{
			to.Write((byte)Word.Unfit);
			to.Write((byte)unfit.Count);
			foreach (var number in unfit) to.Write((byte)number);
		});
		nextWord = 0f; // the captain sees at once what comes of it
	}

	// ---- on the machine of the guest who sails her

	/// <summary>An order to the host. Whoever can't follow it comes with its answer.</summary>
	internal void Ask(Duty duty, IEnumerable<int> whom)
	{
		var numbers = whom.ToList();
		asked = duty;
		Radio.Send(ship, to =>
		{
			to.Write((byte)Word.Order);
			to.Write((byte)numbers.Count);
			foreach (var number in numbers) to.Write((byte)number);
			Write(to, duty, MostTargets);
		});
	}

	/// <summary>Whether drones go on with their orders after rearming.</summary>
	internal void GoOn(bool again)
	{
		Again = again;
		if (Guest) Radio.Send(ship, to =>
		{
			to.Write((byte)Word.Again);
			to.Write(again);
		});
	}

	public void Hear(BinaryReader from)
	{
		var word = (Word)from.ReadByte();
		if (ship.IsServer)
		{
			if (word == Word.Order) Obey(from);
			else if (word == Word.Again) Again = from.ReadBoolean();
			else if (word == Word.Shield) shield.Switch(from.ReadBoolean());
			return;
		}
		switch (word)
		{
			case Word.State:
				Learn(from);
				break;
			case Word.Shield:
				shield.Learn(from.ReadBoolean(), from.ReadSingle(), from.ReadByte());
				break;
			case Word.Said:
				Say(from.ReadString());
				break;
			case Word.Leaves when TubeOf(from.ReadByte()) is { Leaving: false } tube: // else the captain has fired it
				tube.Leaving = true;
				Fill(tube, 0);
				break;
			case Word.Unfit when asked != null:
				DronePanel.Shown?.Refused(asked, from.ReadBytes(from.ReadByte()).Select(n => (int)n).ToList());
				break;
		}
	}

	internal Shield shield;

	/// <summary>From the captain to the host: up or down.</summary>
	internal void AskShield(bool up) => Radio.Send(ship, to =>
	{
		to.Write((byte)Word.Shield);
		to.Write(up);
	});

	/// <summary>From the host to all who see her.</summary>
	internal void TellShield(bool up, float charge, byte hits) => Radio.Spread(ship, to =>
	{
		to.Write((byte)Word.Shield);
		to.Write(up);
		to.Write(charge);
		to.Write(hits);
	});

	private static void Fill(DroneTube tube, int ammo)
	{
		if (tube.ammo == ammo) return;
		tube.ammo = ammo;
		tube.Station.AccountAmmo();
		tube.Station.Updated();
	}

	private void Learn(BinaryReader from)
	{
		var now = Time.timeSinceLevelLoad;
		(Again, stock, rearms, replaces) = (from.ReadBoolean(), from.ReadInt32(), from.ReadSingle(), from.ReadSingle());
		var kits = new List<string>();
		for (int i = 0, count = from.ReadByte(); i < count; i++)
		{
			kits.Add(from.ReadString());
			spent[kits[i]] = from.ReadByte();
		}
		told ??= new (Berth, float, bool)[Tubes + 1];
		heardAt = now;
		for (var number = 1; number <= Tubes; number++)
		{
			told[number] = ((Berth)from.ReadByte(), from.ReadSingle(), from.ReadBoolean());
			if (TubeOf(number) is { Leaving: false } tube) Fill(tube, told[number].Berth == Berth.Ready ? 1 : 0);
		}

		var before = flying.Where(d => d.Craft != null).ToDictionary(d => d.Craft, d => d.Number);
		flying.Clear();
		foreach (var bay in bays) bay.Coming.Clear();
		for (int i = 0, count = from.ReadByte(); i < count; i++)
		{
			var drone = new Drone { Carrier = this, Number = from.ReadByte(), Craft = Find(from.ReadUInt32()) as Aircraft };
			(drone.Kit, drone.From) = (kits.ElementAtOrDefault(from.ReadSByte()), launchers.ElementAtOrDefault(from.ReadSByte()));
			bays.ElementAtOrDefault(from.ReadSByte())?.Coming.Add(drone);
			drone.Home = from.ReadBoolean();
			drone.Duty = Read(from, out _);
			(drone.Duty.Lead, drone.Duty.Flew) = (from.ReadByte(), from.ReadBoolean());
			drone.Heard = new Report { Does = (Does)from.ReadByte(), Prey = Find(from.ReadUInt32()), Left = from.ReadInt16(), Full = from.ReadInt16(), Fuel = from.ReadSingle() };
			flying.Add(drone);
		}
		foreach (var drone in flying)
		{
			if (drone.Craft == null) continue; // not here yet
			if (Markings.Of(drone.Craft) != drone.Number) Markings.Put(drone.Craft, drone.Number);
			if (before.TryGetValue(drone.Craft, out var was) && was != drone.Number && Picked.Remove(was)) Picked.Add(drone.Number);
		}
	}
}
