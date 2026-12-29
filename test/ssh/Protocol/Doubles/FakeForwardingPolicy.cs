// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A forwarding policy as a consumer would supply one; it has nothing to say.</summary>
internal sealed class FakeForwardingPolicy : ISshForwardingPolicy
{
	public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult(SshForwardingDecision.Abstain);
}
