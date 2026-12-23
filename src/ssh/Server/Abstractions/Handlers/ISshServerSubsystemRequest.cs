// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// The request a server hands to a subsystem, which also says who asks and what decides about their paths.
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
}
