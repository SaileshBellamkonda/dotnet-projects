// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Resume.Server;

/// <summary>What a client sends with the open of a resume channel.</summary>
/// <remarks>Specification: RFC 4251 section 5.</remarks>
internal sealed class SshResumeOpen
{
	public const int SECRET_LENGTH = 32;

	private const byte NEW_SESSION = 0;
	private const byte ATTACH = 1;

	/// <summary>The most secrets one attach offers.</summary>
	public const int MAXIMUM_CANDIDATES = 16;

	/// <summary>Gets the replay size of a new session; zero for an attach.</summary>
	public uint ReplaySize { get; private init; }

	/// <summary>Gets what an attach offers; <see langword="null"/> for a new session.</summary>
	public SshServerResumeAttach? Attach { get; private init; }

	/// <summary>Reads the data, or returns <see langword="null"/> when it is not that of a resume channel.</summary>
	public static SshResumeOpen? Parse(ReadOnlySpan<byte> data)
	{
		try
		{
			SshDataReader reader = new(data);
			byte kind = reader.ReadByte();

			if (kind == NEW_SESSION)
			{
				uint size = reader.ReadUInt32();

				return reader.Remaining == 0 ? new SshResumeOpen { ReplaySize = size } : null;
			}

			if (kind != ATTACH)
			{
				return null;
			}

			uint count = reader.ReadUInt32();

			if (count is 0 or > MAXIMUM_CANDIDATES)
			{
				return null;
			}

			ReadOnlyMemory<byte>[] candidates = new ReadOnlyMemory<byte>[count];

			for (int index = 0; index < candidates.Length; index++)
			{
				ReadOnlySpan<byte> candidate = reader.ReadString();

				if (candidate.Length != SECRET_LENGTH)
				{
					return null;
				}

				candidates[index] = candidate.ToArray();
			}

			ReadOnlySpan<byte> secret = reader.ReadString();

			if (secret.Length != SECRET_LENGTH)
			{
				return null;
			}

			byte[] next = secret.ToArray();
			ulong read = reader.ReadUInt64();

			return reader.Remaining == 0
				? new SshResumeOpen { Attach = new SshServerResumeAttach { Secrets = candidates, NextSecret = next, ClientRead = read } }
				: null;
		}
		catch (SshException)
		{
			return null;
		}
	}
}
