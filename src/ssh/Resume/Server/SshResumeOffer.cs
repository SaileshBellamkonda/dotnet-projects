// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Resume.Server;

/// <summary>The digests of what an attach offers, which is all the keeper looks at and keeps.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshResumeOffer
{
	private readonly byte[][] _candidates;

	private SshResumeOffer(byte[][] candidates, byte[] next, ulong clientRead)
	{
		_candidates = candidates;
		Next = next;
		ClientRead = clientRead;
	}

	/// <summary>Gets the digest of the secret that is current after the attach.</summary>
	public byte[] Next { get; }

	/// <summary>Gets how many bytes the client says it has read.</summary>
	public ulong ClientRead { get; }

	/// <summary>Reads an offer, or returns <see langword="null"/> when its form is not that of one.</summary>
	public static SshResumeOffer? Of(SshServerResumeAttach? attach)
	{
		if (attach is null || attach.Secrets.Count is 0 or > SshResumeOpen.MAXIMUM_CANDIDATES
			|| attach.NextSecret.Length != SshResumeOpen.SECRET_LENGTH
			|| attach.Secrets.Any(static secret => secret.Length != SshResumeOpen.SECRET_LENGTH))
		{
			return null;
		}

		byte[][] candidates = [.. attach.Secrets.Select(static secret => SHA256.HashData(secret.Span))];
		byte[] next = SHA256.HashData(attach.NextSecret.Span);

		// A next secret that is also a candidate would leave a used secret valid.
		return candidates.Any(candidate => candidate.AsSpan().SequenceEqual(next))
			? null
			: new SshResumeOffer(candidates, next, attach.ClientRead);
	}

	/// <summary>Tells whether one candidate is the secret of the digest.</summary>
	public bool Offers(ReadOnlySpan<byte> digest)
	{
		bool offered = false;

		foreach (byte[] candidate in _candidates)
		{
			// Every one is compared, in a time that says nothing about which matched.
			offered |= CryptographicOperations.FixedTimeEquals(candidate, digest);
		}

		return offered;
	}
}
