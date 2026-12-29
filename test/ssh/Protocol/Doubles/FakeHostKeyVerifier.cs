// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A host key verifier as a consumer would supply one.</summary>
internal sealed class FakeHostKeyVerifier : ISshHostKeyVerifier
{
	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Not used by these tests.");
}
