// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Resume.Server;

/// <summary>What a client sends with the open of a resume channel.</summary>
/// <remarks>Specification: RFC 4251 section 5.</remarks>
internal sealed class SshResumeOpen
{
	public const int SECRET_LENGTH = 32;

	private const byte NEW_SESSION = 0;
	private const byte ATTACH = 1;
	private const int MAXIMUM_CANDIDATES = 16;

	/// <summary>Gets the replay size of a new session; zero for an attach.</summary>
	public uint ReplaySize { get; private init; }

	/// <summary>Gets the digests of the secrets an attach offers; none for a new session.</summary>
	public IReadOnlyList<byte[]> Candidates { get; private init; } = [];

	/// <summary>Gets the digest of the secret that is current after the attach.</summary>
	public byte[] Next { get; private init; } = [];

	/// <summary>Gets how many bytes the client says it has read.</summary>
	public ulong ClientRead { get; private init; }

	public bool IsAttach => Candidates.Count > 0;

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

			byte[][] candidates = new byte[count][];

			for (int index = 0; index < candidates.Length; index++)
			{
				ReadOnlySpan<byte> candidate = reader.ReadString();

				if (candidate.Length != SECRET_LENGTH)
				{
					return null;
				}

				candidates[index] = SHA256.HashData(candidate);
			}

			ReadOnlySpan<byte> secret = reader.ReadString();

			if (secret.Length != SECRET_LENGTH)
			{
				return null;
			}

			byte[] next = SHA256.HashData(secret);
			ulong read = reader.ReadUInt64();

			// A next secret that is also a candidate would leave a used secret valid.
			return reader.Remaining == 0 && !candidates.Any(candidate => candidate.AsSpan().SequenceEqual(next))
				? new SshResumeOpen { Candidates = candidates, Next = next, ClientRead = read }
				: null;
		}
		catch (SshException)
		{
			return null;
		}
	}

	/// <summary>Tells whether one candidate is the secret of the digest.</summary>
	public bool Offers(ReadOnlySpan<byte> digest)
	{
		bool offered = false;

		foreach (byte[] candidate in Candidates)
		{
			// Every one is compared, in a time that says nothing about which matched.
			offered |= CryptographicOperations.FixedTimeEquals(candidate, digest);
		}

		return offered;
	}
}
