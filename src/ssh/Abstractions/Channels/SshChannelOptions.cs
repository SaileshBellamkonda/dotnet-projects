// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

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

	/// <summary>Gets a value indicating whether the channel carries a forwarded connection.</summary>
	/// <value>
	/// <see langword="false"/> by default. Such a channel counts toward <see cref="SshLimits.MaximumForwardingChannels"/>,
	/// so that opening or accepting one beyond it throws <see cref="SshChannelOpenException"/> with
	/// <see cref="SshChannelOpenFailureReason.ResourceShortage"/>, and it ends after
	/// <see cref="SshLimits.ForwardingIdleTimeout"/> without data.
	/// </value>
	public bool IsForwarding { get; init; }

	/// <summary>Gets a value indicating whether a channel of another type name is a session channel.</summary>
	/// <value>
	/// <see langword="false"/> by default. When set, <see cref="ISshChannel.ChannelType"/> reads <c>session</c> on this
	/// side, and the rules, the request handlers and the subsystems of session channels apply to it. The type name the
	/// channel was opened with stays on the wire. It is for a private channel type that carries a session.
	/// </value>
	public bool IsSession { get; init; }

	/// <summary>Gets a value indicating whether a program already runs on a session channel.</summary>
	/// <value>
	/// <see langword="false"/> by default. When set, the channel takes the requests of the peer that act on a running
	/// program, <c>window-change</c>, <c>signal</c> and <c>break</c>, and refuses every other. It has a meaning on a
	/// session channel only.
	/// </value>
	public bool IsProgramRunning { get; init; }
}
