// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Extensions.Experimental.PreAuthentication;

// The server's side of one connection: a new challenge, and the one response that answers it.
// Specification: draft-gutmann-ssh-preauth-06 sections 2.1 and 3.
internal sealed class SshPreAuthenticationChallenger(byte[] secret) : ISshIdentificationHandshake
{
	private readonly string _challenge =
		SshPreAuthenticationProof.Encode(RandomNumberGenerator.GetBytes(SshPreAuthenticationProof.CHALLENGE_LENGTH));

	public ValueTask<string?> GetCommentAsync(SshIdentification? peer, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<string?>(SshPreAuthenticationProof.CHALLENGE_PREFIX + _challenge);

	// Gap EXP-G32.
	public ValueTask<bool> AcceptsAsync(SshIdentification peer, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(peer);
		string expected = SshPreAuthenticationProof.RESPONSE_PREFIX + SshPreAuthenticationProof.Respond(_challenge, secret);

		// The comparison takes the same time whatever the response holds; only its length can be told from it.
		return ValueTask.FromResult(CryptographicOperations.FixedTimeEquals(
			Encoding.ASCII.GetBytes(expected),
			Encoding.ASCII.GetBytes(SshPreAuthenticationProof.FirstEntry(peer.Comments))));
	}
}
