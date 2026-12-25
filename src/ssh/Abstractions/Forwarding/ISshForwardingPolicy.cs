// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Forwarding;

/// <summary>
/// Decides what a peer may have forwarded.
/// </summary>
/// <remarks>
/// <para>
/// A policy is asked before anything is connected or listened on for a peer. What the application on this side asks for
/// itself is not put to the policies. A policy that throws or is cancelled refuses the operation. An instance is shared
/// and safe to call from several threads at once.
/// </para>
/// <para>
/// Nothing is allowed unless a policy allows it. One that never does implements <see cref="ISshForwardingRestriction"/>.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.
/// </para>
/// </remarks>
public interface ISshForwardingPolicy
{
	/// <summary>Decides on one operation.</summary>
	/// <param name="context">The connection and what is asked for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the decision.</returns>
	ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default);
}
