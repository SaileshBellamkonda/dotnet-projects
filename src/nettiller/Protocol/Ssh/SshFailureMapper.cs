// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.Ssh.Carriers;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Models;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Maps a failure of the SSH stack to the exception NetTiller reports, with a fixed message that carries no device text and no secret.
/// </summary>
/// <remarks>
/// <para>
/// What a failure means is decided from the original exception (its type, disconnect reason and socket error); only a stand-in (<see cref="SshExceptionSanitizer"/>) travels with the result,
/// because the message of the original can carry text the device sent. A rejected host key is reported with the reason the verifier recorded.
/// </para>
/// <para>
/// Every authentication failure of the SSH library becomes a <see cref="DeviceAuthenticationException"/> with <see cref="DeviceAuthenticationException.IsDeviceRefusal"/> set, because each one is an attempt that
/// reached the device and was turned down; that includes the refusal of the keyboard-interactive responder when the server asks for more than the password. The checks of this side that run before any
/// socket is opened (a user name or an authentication method that is not configured, a private key that cannot be loaded) raise the same type without it.
/// </para>
/// </remarks>
internal static class SshFailureMapper
{
	/// <summary>Maps a failure that occurred while connecting.</summary>
	/// <param name="exception">The failure.</param>
	/// <param name="host">The device host named in the message.</param>
	/// <param name="port">The device port named in the message.</param>
	/// <param name="deviceContext">The device connection context, if it was created.</param>
	/// <param name="jumpContext">The jump host connection context, if it was created.</param>
	/// <param name="bastionOnly">Whether the failure happened before the device connection was attempted (while reaching the jump host).</param>
	/// <param name="timedOut">Whether the connection timeout, not the caller, cancelled the attempt.</param>
	/// <returns>The exception to throw; its message never contains the inner exception's message.</returns>
	internal static NetTillerException MapConnectFailure(
		Exception exception,
		string host,
		int port,
		SshConnectionContext? deviceContext,
		SshConnectionContext? jumpContext,
		bool bastionOnly,
		bool timedOut)
	{
		ArgumentNullException.ThrowIfNull(exception);

		Exception inner = SshExceptionSanitizer.Sanitize(exception);

		SshConnectionContext? rejecting = deviceContext?.HostKeyRejectionReason is not null ? deviceContext
			: jumpContext?.HostKeyRejectionReason is not null ? jumpContext
			: null;
		if (rejecting is not null)
		{
			return new DeviceHostKeyException(rejecting.HostKeyRejectionReason!, inner)
			{
				HostKeyName = rejecting.HostKeyName,
				PresentedFingerprintSha256 = rejecting.HostKeyFingerprintSha256,
			};
		}

		string target = bastionOnly && jumpContext is not null
			? $"jump host '{jumpContext.Host}:{jumpContext.Port}'"
			: $"'{host}:{port}'";

		return exception switch
		{
			_ when timedOut => new DeviceConnectTimeoutException($"Timed out connecting to {target}.", inner),
			TimeoutException => new DeviceConnectTimeoutException($"Timed out connecting to {target}.", inner),
			SshAuthenticationException => new DeviceAuthenticationException($"Authentication to {target} failed. Verify the configured credentials.", inner) { IsDeviceRefusal = true },
			SshNegotiationException negotiation => new DeviceConnectionException(NoCommonAlgorithm(target, negotiation.Category), inner),
			SocketException socket => new DeviceConnectionException($"Failed to connect to {target} ({socket.SocketErrorCode}).", inner),
			SshCarrierException { InnerException: SocketException socket } => new DeviceConnectionException($"Failed to connect to {target} ({socket.SocketErrorCode}).", inner),
			SshChannelOpenException refused => new DeviceConnectionException($"The jump host could not open a connection to {target} ({refused.FailureReason}).", inner),
			SshDisconnectedException { DisconnectReason: { } reason } => new DeviceConnectionException($"The SSH connection to {target} failed ({reason}).", inner),
			_ => new DeviceConnectionException($"Failed to connect to {target}.", inner),
		};
	}

	// The category is an enumeration of the library, so no text of the device is in the message.
	private static string NoCommonAlgorithm(string target, SshAlgorithmCategory? category) =>
		$"The SSH connection to {target} failed: the client and the server have no {(category is { } known ? $"common algorithm of the category {known}" : "common algorithm")}. The client offers modern algorithms only; "
		+ "add the ones an older device needs with UpdateSshClient and the package GoldBull.Ssh.Algorithms.Legacy or GoldBull.Ssh.Algorithms.BouncyCastle.";

	/// <summary>Maps a failure of an operation on an established connection (a write, a channel open).</summary>
	/// <param name="exception">The failure.</param>
	/// <param name="message">The fixed message of the exception to create.</param>
	/// <returns>A <see cref="DeviceConnectionException"/> with <paramref name="message"/> and a stand-in for <paramref name="exception"/> as its inner exception.</returns>
	internal static DeviceConnectionException MapOperationFailure(Exception exception, string message)
	{
		ArgumentNullException.ThrowIfNull(exception);
		ArgumentNullException.ThrowIfNull(message);

		return new DeviceConnectionException(message, SshExceptionSanitizer.Sanitize(exception));
	}

	/// <summary>Maps a failure to open a channel on an established connection.</summary>
	/// <param name="exception">The failure.</param>
	/// <param name="connected">Whether the connection is still up. A refusal on a live connection means the device has no free channel; on a dead one it means the connection is gone.</param>
	/// <param name="kind">The kind of the channel that was being opened.</param>
	/// <returns>The exception to throw: <see cref="DeviceConnectTimeoutException"/> when the open timed out, <see cref="DeviceBusyException"/> when the device refused the channel, and
	/// <see cref="DeviceConnectionException"/> otherwise; its message is fixed and its inner exception is a stand-in.</returns>
	/// <remarks>
	/// A refused open (<see cref="SshChannelOpenException"/>) or a refused request on a live connection means the device will not give another channel, which is its session limit or its policy. For a
	/// command channel that holds for every reason a server names, because servers report their session limit with different ones (OpenSSH uses <see cref="SshChannelOpenFailureReason.ConnectFailed"/>).
	/// Only for a forwarded connection does <see cref="SshChannelOpenFailureReason.ConnectFailed"/> mean that the device cannot reach the target, which is a failed connection.
	/// </remarks>
	internal static NetTillerException MapChannelOpenFailure(Exception exception, bool connected, SshChannelKind kind)
	{
		ArgumentNullException.ThrowIfNull(exception);

		Exception inner = SshExceptionSanitizer.Sanitize(exception);

		return exception switch
		{
			TimeoutException => new DeviceConnectTimeoutException("Timed out opening a channel on the device.", inner),
			SshDisconnectedException or SshCarrierException or ObjectDisposedException or InvalidOperationException or IOException or SocketException =>
				new DeviceConnectionException("The connection to the device closed while a channel was being opened.", inner),
			SshChannelOpenException { FailureReason: SshChannelOpenFailureReason.ConnectFailed } when kind == SshChannelKind.DirectTcpIp =>
				new DeviceConnectionException("The device could not connect to the target.", inner),
			SshException when connected => new DeviceBusyException("The device refused to open another channel on this connection.", inner),
			_ => new DeviceConnectionException("A channel could not be opened on the device.", inner),
		};
	}
}
