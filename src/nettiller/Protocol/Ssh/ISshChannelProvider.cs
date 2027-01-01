// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Opens further SSH channels (a command, a TCP connection) as byte streams on the connection that a lease already holds: authenticated, host key pinned, and counted against the
/// device's connection slot.
/// </summary>
/// <remarks>
/// <para>
/// This is the seam between the wire protocol and the features that ride on it. The provider is implemented by the SSH package (<c>Protocol.Ssh</c>), which owns the SSH library; it is consumed
/// by SCP file transfer, which runs <c>scp</c> as an exec channel and by any feature that needs another channel on the same connection. A consumer opens no connection of its own, so
/// there is one authentication, one host-key decision, and one slot per device. No type of an SSH library appears in this contract.
/// </para>
/// <para>
/// A provider is obtained from a lease as a capability (<see cref="IDeviceCapabilityProvider{T}"/>), one instance per lease. It states what it can open in <see cref="Capabilities"/>:
/// a kind it does not support is reported as <see langword="false"/> there. A kind the provider supports but cannot open right now because the
/// connection already carries <see cref="SshChannelCapabilities.MaxConcurrentChannels"/> channels fails at once with a <see cref="DeviceBusyException"/>; it never waits for a slot.
/// </para>
/// <para>
/// Every open is cancellation-first and bounded by <see cref="SshChannelOptions.OpenTimeout"/>; a timeout throws a <see cref="DeviceConnectTimeoutException"/>. A device that refuses the channel on a
/// connection that is still up (its own session limit, a forwarding policy) throws a <see cref="DeviceBusyException"/>, and the connection and its other channels stay usable; a connection that is gone
/// throws a <see cref="DeviceConnectionException"/>. When the lease ends, the implementation closes the connection first and then closes the channels, each within a bound, and counts a close it had to
/// abandon. Implementations must be safe for concurrent opens.
/// </para>
/// </remarks>
public interface ISshChannelProvider
{
	/// <summary>Gets what the provider can open.</summary>
	/// <value>The capabilities of the implementation; they do not change during the life of the lease.</value>
	SshChannelCapabilities Capabilities { get; }

	/// <summary>Opens a channel that runs a command on the device.</summary>
	/// <param name="command">The command, passed to the remote shell as it is. The caller quotes it.</param>
	/// <param name="options">The bounds of the channel, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the channel, with <see cref="SshChannelKind.Exec"/>.</returns>
	/// <remarks>
	/// <para>The command text can hold a path or a secret and is never written to a log or an exception message.</para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<ISshChannel> OpenExecAsync(string command, SshChannelOptions? options = null, CancellationToken cancellationToken = default);

	/// <summary>Opens a channel that carries a TCP connection from the device to a host and port on the device's side of the network.</summary>
	/// <param name="host">The host name or address, as the device resolves it.</param>
	/// <param name="port">The TCP port, from 1 to 65535.</param>
	/// <param name="options">The bounds of the channel, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the channel, with <see cref="SshChannelKind.DirectTcpIp"/>.</returns>
	/// <remarks>
	/// <para>
	/// The channel is a <c>direct-tcpip</c> channel (RFC 4254 section 7.2); nothing listens on the local machine. The host key of an inner target is pinned by the target the caller named.
	/// </para>
	/// <para>
	/// A refusal shows in one of two ways, depending on when the implementation learns of it: the open fails (a <see cref="DeviceConnectionException"/> when the device cannot reach the target, a
	/// <see cref="DeviceBusyException"/> when it will not forward), or the open succeeds and the stream ends without a byte. A caller handles both. The SSH implementation of this repository fails the open.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<ISshChannel> OpenDirectTcpIpAsync(string host, int port, SshChannelOptions? options = null, CancellationToken cancellationToken = default);
}
