// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>The first thing a helper process is told: the identity to take.</summary>
/// <remarks>
/// <para>
/// It is the seconds the process takes to close what it opens, the number of group ids, four bytes each, none for a
/// process that keeps the identity of the server, and then the user id and each group id. It goes over the channel, not the command line, which has no room for every group.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal static class SshHelperPreamble
{
	// NGROUPS_MAX of linux/limits.h.
	private const int MOST_GROUPS = 65536;

	public static async Task WriteAsync(
		Stream channel,
		SshHelperIdentity? identity,
		TimeSpan timeToClose,
		CancellationToken cancellationToken)
	{
		int count = identity?.Groups.Count ?? 0;

		if (identity is not null && count is 0 or > MOST_GROUPS)
		{
			throw new ArgumentException("An identity has from one to 65536 groups.", nameof(identity));
		}

		byte[] message = new byte[identity is null ? 2 * sizeof(int) : (count + 3) * sizeof(int)];
		BinaryPrimitives.WriteInt32LittleEndian(message, (int)Math.Ceiling(timeToClose.TotalSeconds));
		BinaryPrimitives.WriteInt32LittleEndian(message.AsSpan(sizeof(int)), count);

		if (identity is not null)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(2 * sizeof(int)), identity.User);

			for (int i = 0; i < count; i++)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan((i + 3) * sizeof(int)), identity.Groups[i]);
			}
		}

		await channel.WriteAsync(message, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reads the identity, or <see langword="null"/> to keep that of the server, and the time to close.</summary>
	/// <remarks>Synchronous: the process reads it on its main thread, before anything is awaited.</remarks>
	/// <exception cref="IOException">Thrown when the message is cut short or not as written.</exception>
	public static (SshHelperIdentity? Identity, TimeSpan TimeToClose) Read(Stream channel)
	{
		byte[] head = new byte[2 * sizeof(int)];
		channel.ReadExactly(head);
		int seconds = BinaryPrimitives.ReadInt32LittleEndian(head);
		int count = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(sizeof(int)));
		TimeSpan timeToClose = TimeSpan.FromSeconds(seconds);

		if (seconds < 0 || count is < 0 or > MOST_GROUPS)
		{
			throw new IOException("The identity of a helper process is not as written.");
		}

		if (count == 0)
		{
			return (null, timeToClose);
		}

		byte[] ids = new byte[(count + 1) * sizeof(int)];
		channel.ReadExactly(ids);
		uint[] groups = new uint[count];

		for (int i = 0; i < count; i++)
		{
			groups[i] = BinaryPrimitives.ReadUInt32LittleEndian(ids.AsSpan((i + 1) * sizeof(int)));
		}

		return (new SshHelperIdentity(BinaryPrimitives.ReadUInt32LittleEndian(ids), groups), timeToClose);
	}
}
