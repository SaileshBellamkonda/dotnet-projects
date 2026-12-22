// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipelines;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>Writes and reads packets of RFC 4253 section 6 as bytes, without a connection.</summary>
internal static class PacketWire
{
	/// <summary>Writes payloads as packets and returns everything that went out.</summary>
	public static async Task<byte[]> WriteAsync(Action<SshPacketWriter> protect, uint firstSequenceNumber, params byte[][] payloads)
	{
		using MemoryStream stream = new();
		PipeWriter output = PipeWriter.Create(stream, new StreamPipeWriterOptions(leaveOpen: true));
		SshPacketWriter writer = new(output, firstSequenceNumber: firstSequenceNumber);
		protect(writer);

		foreach (byte[] payload in payloads)
		{
			await writer.WriteAsync(payload, TestContext.Current.CancellationToken);
		}

		await output.CompleteAsync();

		return stream.ToArray();
	}

	/// <summary>Gets a reader of a stream that ends after the given bytes.</summary>
	public static SshPacketReader Reader(byte[] wire, Action<SshPacketReader> protect, uint firstSequenceNumber = 0)
	{
		SshPacketReader reader = new(PipeReader.Create(new MemoryStream(wire)), new SshLimits(), firstSequenceNumber);
		protect(reader);

		return reader;
	}

	public static async Task<byte[]> ReadAsync(SshPacketReader reader) =>
		(await reader.ReadAsync(TestContext.Current.CancellationToken)).Payload.ToArray();

	/// <summary>Checks that the next read fails with the reason, and returns the failure.</summary>
	public static async Task<SshException> RefusedAsync(SshPacketReader reader, SshDisconnectReason reason)
	{
		SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => ReadAsync(reader));
		Assert.Equal(reason, exception.DisconnectReason);

		return exception;
	}
}
