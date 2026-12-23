// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// The request a server hands to a subsystem, which also says who asks, what decides about their paths, what approves
/// what is held and where to record what they do.
/// </summary>
/// <remarks>
/// <para>
/// A server passes this to <see cref="ISshSubsystem.RunAsync"/> after authorization allowed the subsystem. A subsystem
/// that decides by user or by path tests the request for this type; a request that is not of it says nothing about how
/// the user authenticated and names no path policy.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.5.
/// </para>
/// </remarks>
public interface ISshServerSubsystemRequest : ISshSubsystemRequest
{
	/// <summary>Gets the authenticated user.</summary>
	/// <value>The user and how they authenticated.</value>
	SshAuthenticatedUser User { get; }

	/// <summary>Gets the path policies of the server.</summary>
	/// <value>
	/// The policies added to this server with its path policy verbs, in the order they were added. A policy registered
	/// in the container by other means is not among them. It is empty when there are none, and a subsystem that serves
	/// files then denies every path.
	/// </value>
	IReadOnlyList<ISshPathPolicy> PathPolicies { get; }

	/// <summary>Gets what decides about a request of the subsystem that a policy holds for approval.</summary>
	/// <value>
	/// It asks the <see cref="ISshApprover"/> of the server and records the answer. It accepts nothing without an
	/// approver, after <see cref="SshServerOptions.ApprovalTimeout"/>, on a failure, or on an approval that names nobody
	/// or the user who asks. A subsystem asks this, not an approver of its own, so that these hold.
	/// </value>
	ISshApprover Approver { get; }

	/// <summary>Gets what takes the audit events of the connection.</summary>
	/// <value>
	/// It fills in the time, the connection, the user and the addresses of an event that leaves them unset, so a time of
	/// <see langword="default"/> is the time of the call. It asks for no refusal when nothing takes events.
	/// </value>
	ISshAuditRecorder Audit { get; }
}
