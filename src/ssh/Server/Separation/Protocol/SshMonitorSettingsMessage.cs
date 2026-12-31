// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Separation.Protocol;

/// <summary>What the monitor tells the network process once, after the hello, about the connection it serves.</summary>
/// <remarks>
/// <para>
/// Every field is named here. It holds no secret, no key but public host keys and no policy.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal sealed class SshMonitorSettings : SshMonitorMessage
{
	// Says that a time that may be absent is absent.
	private const long ABSENT = long.MinValue;

	public override SshMonitorMessageType Type => SshMonitorMessageType.Settings;

	public string ConnectionId { get; set; } = "";

	public string Banner { get; set; } = "";

	public string RemoteAddress { get; set; } = "";

	public ushort RemotePort { get; set; }

	public string LocalAddress { get; set; } = "";

	public ushort LocalPort { get; set; }

	public byte[][] HostKeys { get; set; } = [];

	public bool RunsCommands { get; set; }

	public bool RunsShell { get; set; }

	/// <summary>Gets or sets a value that indicates whether the client's socket is a front end's, which begins with a header.</summary>
	public bool FrontEnd { get; set; }

	/// <summary>Gets or sets the time an approval may take, which bounds how long one holds the idle limit.</summary>
	public TimeSpan ApprovalTimeout { get; set; }

	/// <summary>Gets or sets the limits of the server, each of which is carried.</summary>
	public SshLimits Limits { get; set; } = new();

	public override void Serialize(SshMonitorWire wire)
	{
		ConnectionId = wire.Text(ConnectionId, SshMonitorMaximum.NAME);
		Banner = wire.Text(Banner, SshMonitorMaximum.ROUND);
		RemoteAddress = wire.Text(RemoteAddress, SshMonitorMaximum.HOST);
		RemotePort = wire.UInt16(RemotePort);
		LocalAddress = wire.Text(LocalAddress, SshMonitorMaximum.HOST);
		LocalPort = wire.UInt16(LocalPort);
		HostKeys = wire.Blobs(HostKeys, SshMonitorMaximum.HOST_KEYS, SshMonitorMaximum.KEY_BLOB, minimum: 1);
		RunsCommands = wire.Boolean(RunsCommands);
		RunsShell = wire.Boolean(RunsShell);
		FrontEnd = wire.Boolean(FrontEnd);
		ApprovalTimeout = new TimeSpan(wire.Int64(ApprovalTimeout.Ticks));
		SshLimits limits = Limits;
		limits.MaximumPacketLength = (int)wire.UInt32((uint)limits.MaximumPacketLength);
		limits.MaximumIdentificationLines = (int)wire.UInt32((uint)limits.MaximumIdentificationLines);
		limits.MaximumIdentificationLineLength = (int)wire.UInt32((uint)limits.MaximumIdentificationLineLength);
		limits.MaximumIgnoredMessagesBeforeAuthentication = (int)wire.UInt32((uint)limits.MaximumIgnoredMessagesBeforeAuthentication);
		limits.MaximumHandshakeMemory = (int)wire.UInt32((uint)limits.MaximumHandshakeMemory);
		limits.MaximumChannels = (int)wire.UInt32((uint)limits.MaximumChannels);
		limits.MaximumPendingChannelOpens = (int)wire.UInt32((uint)limits.MaximumPendingChannelOpens);
		limits.MaximumPendingGlobalRequests = (int)wire.UInt32((uint)limits.MaximumPendingGlobalRequests);
		limits.MaximumPendingChannelRequests = (int)wire.UInt32((uint)limits.MaximumPendingChannelRequests);
		limits.MaximumPendingRequestBytes = (int)wire.UInt32((uint)limits.MaximumPendingRequestBytes);
		limits.MaximumQueuedReplies = (int)wire.UInt32((uint)limits.MaximumQueuedReplies);
		limits.MaximumChannelEnvironmentVariables = (int)wire.UInt32((uint)limits.MaximumChannelEnvironmentVariables);
		limits.MaximumForwardingListeners = (int)wire.UInt32((uint)limits.MaximumForwardingListeners);
		limits.MaximumForwardingChannels = (int)wire.UInt32((uint)limits.MaximumForwardingChannels);
		limits.MaximumAuthenticationAttempts = (int)wire.UInt32((uint)limits.MaximumAuthenticationAttempts);
		limits.MaximumPublicKeyQueries = (int)wire.UInt32((uint)limits.MaximumPublicKeyQueries);
		limits.MaximumPeerReExchangesPerMinute = (int)wire.UInt32((uint)limits.MaximumPeerReExchangesPerMinute);
		limits.MaximumQueuedBytes = (int)wire.UInt32((uint)limits.MaximumQueuedBytes);
		limits.MaximumBufferedBytes = wire.Int64(limits.MaximumBufferedBytes);
		limits.ReExchangeDataLimit = wire.Int64(limits.ReExchangeDataLimit);
		limits.DefaultWindowSize = wire.UInt32(limits.DefaultWindowSize);
		limits.DefaultMaximumChannelPacketSize = wire.UInt32(limits.DefaultMaximumChannelPacketSize);
		limits.ReExchangeInterval = new TimeSpan(wire.Int64(limits.ReExchangeInterval.Ticks));
		limits.HandshakeTimeout = new TimeSpan(wire.Int64(limits.HandshakeTimeout.Ticks));
		limits.ReExchangeTimeout = new TimeSpan(wire.Int64(limits.ReExchangeTimeout.Ticks));
		limits.AuthenticationTimeout = new TimeSpan(wire.Int64(limits.AuthenticationTimeout.Ticks));
		limits.ForwardingConnectTimeout = new TimeSpan(wire.Int64(limits.ForwardingConnectTimeout.Ticks));
		limits.ForwardingIdleTimeout = Optional(wire, limits.ForwardingIdleTimeout);
		limits.ConnectionIdleTimeout = Optional(wire, limits.ConnectionIdleTimeout);
		limits.ChannelIdleTimeout = Optional(wire, limits.ChannelIdleTimeout);
	}

	private static TimeSpan? Optional(SshMonitorWire wire, TimeSpan? value)
	{
		long ticks = wire.Int64(value?.Ticks ?? ABSENT);

		return ticks == ABSENT ? null : new TimeSpan(ticks);
	}
}
