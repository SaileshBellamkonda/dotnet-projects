// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;

namespace GoldBull.Ssh.Forwarding;

/// <summary>
/// The far side of a forwarded channel: a connection to a target, or one a listener took.
/// </summary>
/// <remarks>
/// <para>
/// The libraries copy bytes between this and the channel in both directions, pass an end of file on with
/// <see cref="ISshDuplex.CompleteWritesAsync"/>, and dispose it when the channel closes or forwarding is cancelled.
/// Cancelling a pending read or write stops it.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 5.3 and 7.2.
/// </para>
/// </remarks>
public interface ISshForwardedConnection : ISshDuplex
{
	/// <summary>Gets where the connection came from.</summary>
	/// <value>Set on a connection a listener took, where the protocol can tell; otherwise <see langword="null"/>.</value>
	SshForwardingEndpoint? Originator { get; }
}
