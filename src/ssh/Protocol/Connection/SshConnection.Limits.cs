// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Connection;

// What goes beyond a limit is refused or ends the connection. The disconnect and the log name the limit, never anything
// the peer sent.
// Specification: RFC 4254 sections 4 and 5; RFC 4253 section 11.1.
public sealed partial class SshConnection
{
	/// <summary>Gets the number of requests of one channel that can wait for an answer.</summary>
	internal int MaximumPendingChannelRequests { get; }

	/// <summary>Gets the number of environment variables one channel takes.</summary>
	internal int MaximumEnvironmentVariables { get; }

	/// <summary>Creates the failure for a peer that went beyond a limit.</summary>
	/// <param name="limit">The setting of <see cref="SshLimits"/>, or the bound of a channel.</param>
	internal static SshDisconnectedException Exceeded(string limit)
	{
		string description = $"Limit exceeded: {limit}.";

		return new SshDisconnectedException(description)
		{
			DisconnectReason = SshDisconnectReason.ProtocolError,
			Disconnect = new SshDisconnect { Reason = SshDisconnectReason.ProtocolError, Description = description, SentByPeer = false },
		};
	}

	/// <summary>Records that something of the peer was refused at a limit.</summary>
	internal void Refused(string limit) => SshConnectionLog.LimitRefused(_transport.Logger, limit);

	internal void ReplyHandlerFailed(Exception exception) => SshConnectionLog.ReplyHandlerFailed(_transport.Logger, exception.GetType().FullName ?? exception.GetType().Name);
}
