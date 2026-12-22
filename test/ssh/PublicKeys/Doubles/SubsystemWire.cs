// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

namespace GoldBull.Ssh.PublicKeys.Doubles;

/// <summary>One packet of the subsystem: its name and what follows.</summary>
internal sealed record SubsystemPacket(string Name, PeerDataReader Data);

/// <summary>Writes and reads the packets of RFC 4819 section 3.2 by hand.</summary>
internal sealed class SubsystemWire(Stream stream)
{
	/// <summary>The fields of a request after its name.</summary>
	public static byte[] Packet(string name, Action<PeerDataWriter>? fields = null)
	{
		PeerDataWriter body = new PeerDataWriter().WriteString(name);
		fields?.Invoke(body);
		byte[] bytes = body.ToArray();

		return new PeerDataWriter().WriteUInt32((uint)bytes.Length).WriteRaw(bytes).ToArray();
	}

	public async Task SendBytesAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
	{
		await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	public Task SendAsync(string name, CancellationToken cancellationToken, Action<PeerDataWriter>? fields = null) =>
		SendBytesAsync(Packet(name, fields), cancellationToken);

	/// <summary>Reads the next packet, or returns <see langword="null"/> when the channel has ended.</summary>
	public async Task<SubsystemPacket?> ReadAsync(CancellationToken cancellationToken)
	{
		byte[] header = new byte[4];
		int read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);

		if (read == 0)
		{
			return null;
		}

		Assert.Equal(header.Length, read);
		byte[] body = new byte[BinaryPrimitives.ReadUInt32BigEndian(header)];
		await stream.ReadExactlyAsync(body, cancellationToken).ConfigureAwait(false);
		PeerDataReader reader = new(body);
		string name = reader.ReadText();

		return new SubsystemPacket(name, reader);
	}

	/// <summary>Reads a <c>status</c> and returns its code.</summary>
	public async Task<SshPublicKeyStatus> ReadStatusAsync(CancellationToken cancellationToken)
	{
		SubsystemPacket? packet = await ReadAsync(cancellationToken).ConfigureAwait(false);

		Assert.NotNull(packet);
		Assert.Equal("status", packet.Name);

		return (SshPublicKeyStatus)packet.Data.ReadUInt32();
	}

	/// <summary>Sends a version and returns the server's.</summary>
	public async Task<uint> ExchangeVersionsAsync(uint version, CancellationToken cancellationToken)
	{
		await SendAsync("version", cancellationToken, fields => fields.WriteUInt32(version)).ConfigureAwait(false);
		SubsystemPacket? packet = await ReadAsync(cancellationToken).ConfigureAwait(false);

		Assert.NotNull(packet);
		Assert.Equal("version", packet.Name);

		return packet.Data.ReadUInt32();
	}
}
