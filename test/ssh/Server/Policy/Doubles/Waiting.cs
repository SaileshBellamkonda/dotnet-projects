// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Text;

namespace GoldBull.Ssh.Server.Policy.Doubles;

/// <summary>Waits for what the server does on its own time. The token of the test bounds every wait.</summary>
internal static class Waiting
{
	public static async Task UntilAsync(Func<bool> condition, CancellationToken cancellationToken)
	{
		while (!condition())
		{
			await Task.Delay(10, cancellationToken);
		}
	}

	/// <summary>
	/// Advances the clock until <paramref name="task"/> completes, so that a timer the server has not yet set when the
	/// wait starts still fires.
	/// </summary>
	public static async Task AdvanceUntilAsync(ManualTimeProvider time, Task task, TimeSpan step, CancellationToken cancellationToken)
	{
		while (!task.IsCompleted)
		{
			time.Advance(step);
			await Task.WhenAny(task, Task.Delay(10, cancellationToken));
			cancellationToken.ThrowIfCancellationRequested();
		}

		await task;
	}

	/// <summary>Reads what the server sends until it closes the connection, and returns it as text.</summary>
	public static async Task<string> UntilDroppedAsync(ISshCarrier carrier, CancellationToken cancellationToken)
	{
		using MemoryStream received = new();

		try
		{
			await carrier.Stream.CopyToAsync(received, cancellationToken);
		}
		catch (IOException)
		{
			// A carrier that is aborted fails the read; it is closed all the same.
		}

		return Encoding.Latin1.GetString(received.ToArray());
	}

	/// <summary>Connects as a client that only identifies itself and returns the number of the first message.</summary>
	/// <remarks>The carrier stays open, so the connection goes on counting until the caller disposes it.</remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the carrier under the peer.")]
	public static async Task<byte> FirstMessageAsync(ISshCarrier carrier, CancellationToken cancellationToken)
	{
		ScriptedPeer peer = new(carrier);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, cancellationToken);
		await peer.ReadLineAsync(cancellationToken);

		return (await peer.ReadPacketAsync(cancellationToken))[0];
	}

	/// <summary>
	/// Reads a refusal before the key exchange: the identification line and one unencrypted disconnect packet
	/// (RFC 4253 sections 6 and 11.1), with no key exchange message.
	/// </summary>
	public static async Task<SshDisconnectReason> RefusalAsync(ISshCarrier carrier, CancellationToken cancellationToken)
	{
		string received = await UntilDroppedAsync(carrier, cancellationToken);

		Assert.StartsWith("SSH-2.0-", received, StringComparison.Ordinal);
		byte[] packet = Encoding.Latin1.GetBytes(received[(received.IndexOf('\n', StringComparison.Ordinal) + 1)..]);
		Assert.True(packet.Length >= 10, "No disconnect message followed the identification line.");
		Assert.Equal(SshMessageNumbers.DISCONNECT, packet[5]);
		// One packet only: the length field covers the rest.
		Assert.Equal(packet.Length, 4 + (int)BinaryPrimitives.ReadUInt32BigEndian(packet));

		return (SshDisconnectReason)BinaryPrimitives.ReadUInt32BigEndian(packet.AsSpan(6));
	}
}
