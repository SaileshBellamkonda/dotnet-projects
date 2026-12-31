// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>
/// An operation the client is about to start on a connection.
/// </summary>
/// <remarks>
/// <para>
/// A channel open of a consumer is judged with this context as it is.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public class SshOperationMiddlewareContext : SshClientContext
{
	/// <summary>Gets what is started.</summary>
	/// <value>The kind.</value>
	public required SshClientOperationKind Kind { get; init; }

	/// <summary>Gets the type of the channel.</summary>
	/// <value>Set when a channel is opened.</value>
	public string? ChannelType { get; init; }
}
