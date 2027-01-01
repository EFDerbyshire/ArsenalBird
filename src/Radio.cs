using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Mirage;
using Mirage.Serialization;
using NuclearOption.Networking;
using UnityEngine;

namespace ArsenalBirdTest;

/// <summary>Something on a ship that talks to its counterpart on the other machine.</summary>
internal interface IRadio
{
	/// <summary>On the host: from the ship's captain. On any other machine: from the host.</summary>
	void Hear(BinaryReader from);
}

internal struct Signal
{
	public uint Ship;
	public byte[] Words;
}

// Messages about a ship that the game has none of its own for: between the host and the player who sails her, and from the host to all who see her.
internal static class Radio
{
	private const int Most = 8192; // bytes

	/// <summary>Who hears a message, by its number. 0 is the ship's own IRadio; the others are for orders any ship may give, whatever is aboard.</summary>
	internal static readonly Dictionary<byte, Action<Unit, BinaryReader>> Lines = new();

	/// <summary>On the host: whether a player on another machine sails the ship.</summary>
	internal static bool Guest(Unit ship) => ship.IsServer && ship.Owner is { IsHost: false };

	/// <summary>From the host to the guest who sails her, or from that guest to the host. It arrives, and in the order sent.</summary>
	internal static void Send(Unit ship, Action<BinaryWriter> write, byte line = 0)
	{
		if (!ship.IsServer) ship.Client.Send(Pack(ship, write, line));
		else if (Guest(ship)) ship.Owner.Send(Pack(ship, write, line));
	}

	/// <summary>From the host to every guest who has the ship. One may get lost or overtake another, so send the whole state each time, at most 1000 bytes, and again now and then for whoever joins later.</summary>
	internal static void Spread(Unit ship, Action<BinaryWriter> write)
	{
		if (ship.IsServer) ship.Server.SendToObservers(ship.Identity, Pack(ship, write, 0), excludeLocalPlayer: true, excludeOwner: false, Channel.Unreliable);
	}

	private static Signal Pack(Unit ship, Action<BinaryWriter> write, byte line)
	{
		using var words = new MemoryStream();
		using (var to = new BinaryWriter(words))
		{
			to.Write(line);
			write(to);
		}
		return new Signal { Ship = ship.persistentID.Id, Words = words.ToArray() };
	}

	private static void Hear(INetworkPlayer from, Signal signal, bool host)
	{
		// The ship may be gone by now, or not here yet.
		if (signal.Words == null || !UnitRegistry.TryGetUnit(new PersistentID { Id = signal.Ship }, out var ship) || ship == null || ship.disabled || ship.IsServer != host) return;
		if (host && ship.Owner != from) return; // only her captain gives orders
		try
		{
			using var words = new BinaryReader(new MemoryStream(signal.Words));
			var line = words.ReadByte();
			if (line != 0) Lines[line](ship, words);
			else if (ship.TryGetComponent<IRadio>(out var radio)) radio.Hear(words);
		}
		catch (Exception e) // the network layer would count it against the player, and throw them out in the end
		{
			Debug.LogError($"[Arsenal Bird] A message for {ship.unitName} was not understood: {e}");
		}
	}

	[HarmonyPatch]
	private static class Hooks
	{
		static Hooks()
		{
			// The game's own messages get these from its build tool.
			Writer<Signal>.Write = (to, signal) =>
			{
				to.WriteUInt32(signal.Ship);
				to.WriteBytesAndSize(signal.Words, Most);
			};
			Reader<Signal>.Read = from => new Signal { Ship = from.ReadUInt32(), Words = from.ReadBytesAndSize(Most) };
			MessagePacker.RegisterMessage<Signal>();
		}

		// Both have a new list of listeners each time.
		[HarmonyPatch(typeof(NetworkManagerNuclearOption), "OnServerStarted")]
		[HarmonyPostfix]
		private static void Host(NetworkManagerNuclearOption __instance) => __instance.Server.MessageHandler.RegisterHandler<Signal>((from, signal) => Hear(from, signal, true), allowUnauthenticated: false);

		[HarmonyPatch(typeof(NetworkManagerNuclearOption), "ClientStarted")]
		[HarmonyPostfix]
		private static void Join(NetworkManagerNuclearOption __instance) => __instance.Client.MessageHandler.RegisterHandler<Signal>((from, signal) => Hear(from, signal, false), allowUnauthenticated: false);
	}
}
