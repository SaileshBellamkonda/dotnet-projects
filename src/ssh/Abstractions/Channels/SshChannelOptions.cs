// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// The settings of one channel, given by the side that opens it or accepts it.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 sections 5.1 and 5.2.
/// </para>
/// </remarks>
public sealed class SshChannelOptions
{
	/// <summary>Gets the encoded fields that travel with the open or with its confirmation.</summary>
	/// <value>Read before the open or the acceptance completes; empty by default.</value>
	public ReadOnlyMemory<byte> Data { get; init; }

	/// <summary>Gets the window to grant the peer.</summary>
	/// <value>In bytes; <see langword="null"/> for the configured default.</value>
	public uint? WindowSize { get; init; }

	/// <summary>Gets the largest data packet to accept from the peer.</summary>
	/// <value>In bytes; <see langword="null"/> for the configured default.</value>
	public uint? MaximumPacketSize { get; init; }

	/// <summary>Gets the handlers for requests the peer sends on this channel.</summary>
	/// <value>
	/// They are asked before the registered handlers, so they can hold the state of this channel. Empty by default.
	/// </value>
	public IReadOnlyList<ISshChannelRequestHandler> RequestHandlers { get; init; } = [];
}
