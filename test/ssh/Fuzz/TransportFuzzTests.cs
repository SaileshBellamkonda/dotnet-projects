// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.IO.Pipelines;

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// What arrives before anybody is authenticated, the identification line and the packet framing (RFC 4253 sections 4.2
/// and 6).
/// </summary>
public sealed class TransportFuzzTests
{
	[Fact]
	public Task Identification() => Fuzzer.RunAsync(
		[Seeds.Utf8("SSH-2.0-peer_1.0 comment\r\n"), Seeds.Utf8("Welcome\r\nto this host\r\nSSH-2.0-peer\r\n")],
		static async (input, token) =>
		{
			PipeReader reader = PipeReader.Create(new MemoryStream(input));
			byte[] line = await SshIdentificationExchange.ReceiveAsync(reader, new SshLimits(), static _ => { }, token);
			_ = SshIdentification.Parse(line);
		},
		20_000,
		typeof(SshException));

	[Fact]
	public Task Packets() => Fuzzer.RunAsync(
		[Seeds.Join(Packet([SshMessageNumbers.IGNORE, 0, 0, 0, 1, 65]), Packet(new byte[100]))],
		static async (input, token) =>
		{
			SshPacketReader reader = new(PipeReader.Create(new MemoryStream(input)), new SshLimits());

			try
			{
				while (true)
				{
					_ = await reader.ReadAsync(token);
				}
			}
			catch (SshDisconnectedException end) when (end.DisconnectReason == SshDisconnectReason.ConnectionLost)
			{
				// The end of the input.
			}
		},
		20_000,
		typeof(SshException));

	// An unencrypted packet: length, padding length, payload and padding to a multiple of eight.
	private static byte[] Packet(byte[] payload)
	{
		int padding = 8 - ((5 + payload.Length) % 8);
		padding += padding < 4 ? 8 : 0;
		byte[] packet = new byte[5 + payload.Length + padding];
		BinaryPrimitives.WriteUInt32BigEndian(packet, (uint)(1 + payload.Length + padding));
		packet[4] = (byte)padding;
		payload.CopyTo(packet, 5);

		return packet;
	}
}
