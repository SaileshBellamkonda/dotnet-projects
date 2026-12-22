// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// A request that waits for approval. One of its three subjects is set.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshApprovalRequest
{
	/// <summary>Gets the user who asks.</summary>
	/// <value>The authenticated user.</value>
	public required SshAuthenticatedUser User { get; init; }

	/// <summary>Gets the held channel open or request.</summary>
	/// <value>Its data stays valid until the approver's task completes.</value>
	public SshAuthorizationRequest? Authorization { get; init; }

	/// <summary>Gets the held use of a path.</summary>
	/// <value>Set for a file service.</value>
	public SshPathRequest? Path { get; init; }

	/// <summary>Gets the held forwarding.</summary>
	/// <value>Set for a forwarding target or listener.</value>
	public SshForwardingContext? Forwarding { get; init; }
}
