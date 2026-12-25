// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// An access policy without a rule that lets a forwarding through, as a server is to see it: it then refuses without
/// looking up the name of a target for anyone.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshAccessPolicyForwardingRefusals(SshAccessPolicy policy) : ISshForwardingRestriction
{
	public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
		policy.AuthorizeAsync(context, cancellationToken);
}
