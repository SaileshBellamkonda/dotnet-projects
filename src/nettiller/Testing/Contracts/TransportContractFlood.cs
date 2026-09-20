// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// Cuts the endless text of a flood into packets for a peer to send: a unit repeated many times, as one continuous stream.
/// </summary>
/// <remarks>
/// A peer that implements <see cref="ITransportContractPeer.FloodAsync"/> sends the packets one after the other. The packets cut the stream between whole units, so the stream a transport
/// receives is the unit repeated, with no gap and no overlap, which is what the over-limit scenario verifies about the text it still got before the failure.
/// </remarks>
public static class TransportContractFlood
{
	/// <summary>Cuts a flood into packets.</summary>
	/// <param name="unit">The text that is repeated; it must be ASCII, so that a packet never splits a character.</param>
	/// <param name="count">How many times the unit is repeated.</param>
	/// <param name="maxPacketBytes">The largest packet; at least the length of the unit.</param>
	/// <returns>The packets, in order. The same array can be returned several times, so a consumer sends a packet before it asks for the next.</returns>
	/// <exception cref="ArgumentException"><paramref name="unit"/> is empty or not ASCII.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative or <paramref name="maxPacketBytes"/> is less than the length of the unit.</exception>
	public static IEnumerable<byte[]> Packets(string unit, long count, int maxPacketBytes)
	{
		ArgumentException.ThrowIfNullOrEmpty(unit);
		ArgumentOutOfRangeException.ThrowIfNegative(count);
		if (!Ascii.IsValid(unit))
		{
			throw new ArgumentException("The unit of a flood must be ASCII.", nameof(unit));
		}

		ArgumentOutOfRangeException.ThrowIfLessThan(maxPacketBytes, unit.Length);

		return PacketsCore(Encoding.ASCII.GetBytes(unit), count, maxPacketBytes);
	}

	private static IEnumerable<byte[]> PacketsCore(byte[] unit, long count, int maxPacketBytes)
	{
		int unitsPerPacket = maxPacketBytes / unit.Length;
		byte[] packet = new byte[unitsPerPacket * unit.Length];
		for (int i = 0; i < unitsPerPacket; i++)
		{
			unit.CopyTo(packet, i * unit.Length);
		}

		long remaining = count;
		while (remaining > 0)
		{
			long units = Math.Min(remaining, unitsPerPacket);
			yield return units == unitsPerPacket ? packet : packet[..(int)(units * unit.Length)];
			remaining -= units;
		}
	}
}
