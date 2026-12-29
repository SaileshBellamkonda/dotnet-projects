// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Extensions.Experimental.PreAuthentication;

// The client's side of one connection: it answers a challenge and asks nothing of the server. A line without a
// challenge, or with one that is not of the form, is answered with nothing.
// Specification: draft-gutmann-ssh-preauth-06 section 3; EXP-G15 is the choice to wait for the server's line.
internal sealed class SshPreAuthenticationProver(byte[] secret) : ISshIdentificationHandshake
{
	private static readonly SearchValues<char> Alphabet =
		SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/");

	public ValueTask<bool> AcceptsAsync(SshIdentification peer, CancellationToken cancellationToken = default) => ValueTask.FromResult(true);

	public ValueTask<string?> GetCommentAsync(SshIdentification? peer, CancellationToken cancellationToken = default)
	{
		string first = SshPreAuthenticationProof.FirstEntry(peer?.Comments);

		// Gap EXP-G47.
		if (first.Length != SshPreAuthenticationProof.CHALLENGE_PREFIX.Length + SshPreAuthenticationProof.CHALLENGE_TEXT_LENGTH
			|| !first.StartsWith(SshPreAuthenticationProof.CHALLENGE_PREFIX, StringComparison.Ordinal)
			|| first.AsSpan(SshPreAuthenticationProof.CHALLENGE_PREFIX.Length).ContainsAnyExcept(Alphabet))
		{
			return ValueTask.FromResult<string?>(null);
		}

		string challenge = first[SshPreAuthenticationProof.CHALLENGE_PREFIX.Length..];

		return ValueTask.FromResult<string?>(SshPreAuthenticationProof.RESPONSE_PREFIX + SshPreAuthenticationProof.Respond(challenge, secret));
	}
}
