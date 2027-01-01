// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>
/// What an attach to a held resumable session looks like. It is read as strictly as the server reads it, so that no
/// other open passes for one.
/// </summary>
/// <remarks>Specification: RFC 4251 section 5.</remarks>
internal static class SshClientReattach
{
	/// <summary>The channel type of a resumable session.</summary>
	public const string CHANNEL_TYPE = $"resume@{SshPrivateNames.DOMAIN}";

	private const byte ATTACH = 1;
	private const int SECRET_LENGTH = 32;
	private const int MAXIMUM_CANDIDATES = 16;

	/// <summary>Says whether the data of a channel open is that of an attach and nothing more.</summary>
	public static bool IsAttach(ReadOnlySpan<byte> data)
	{
		try
		{
			SshDataReader reader = new(data);

			if (reader.ReadByte() != ATTACH)
			{
				return false;
			}

			uint candidates = reader.ReadUInt32();

			if (candidates is 0 or > MAXIMUM_CANDIDATES)
			{
				return false;
			}

			// The candidates and then the next secret.
			for (int index = 0; index <= candidates; index++)
			{
				if (reader.ReadString().Length != SECRET_LENGTH)
				{
					return false;
				}
			}

			_ = reader.ReadUInt64();

			return reader.Remaining == 0;
		}
		catch (SshException)
		{
			return false;
		}
	}
}
