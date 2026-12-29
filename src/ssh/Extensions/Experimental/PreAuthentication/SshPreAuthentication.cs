// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Negotiation;

namespace GoldBull.Ssh.Extensions.Experimental.PreAuthentication;

// Pre-authentication as an extension of the identification exchange: one side of it, with the secret.
// Specification: draft-gutmann-ssh-preauth-06 section 3.
internal sealed class SshPreAuthentication(bool isServer, byte[] secret) : ISshIdentificationExtension
{
	public const string NAME = "preauth";

	public string Name => NAME;

	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => null;

	public ISshIdentificationHandshake CreateHandshake() =>
		isServer ? new SshPreAuthenticationChallenger(secret) : new SshPreAuthenticationProver(secret);
}
