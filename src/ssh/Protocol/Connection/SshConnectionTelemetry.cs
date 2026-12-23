// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.Metrics;

using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>
/// The metrics of the channels, under the meter <c>GoldBull.Ssh.Protocol</c>. A channel type a peer made up is reported
/// as <c>other</c>, and so is a reason code this side does not know.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshConnectionTelemetry
{
	private const string OTHER = "other";

	private static readonly UpDownCounter<long> OpenChannels =
		SshTransportTelemetry.Instruments.CreateUpDownCounter<long>("ssh.protocol.channels", "{channel}", "The channels that are open.");

	private static readonly Counter<long> RefusedChannels =
		SshTransportTelemetry.Instruments.CreateCounter<long>("ssh.protocol.channels.refused", "{channel}", "The channels of the peer that this side refused.");

	public static void CountOpen(bool isServer, string channelType, int change) => OpenChannels.Add(change, Tags(isServer, channelType));

	public static void CountRefused(bool isServer, string channelType, SshChannelOpenFailureReason reason)
	{
		TagList tags = Tags(isServer, channelType);
		tags.Add("ssh.channel.failure_reason", Enum.IsDefined(reason) ? reason.ToString() : OTHER);
		RefusedChannels.Add(1, tags);
	}

	// The channel types of RFC 4254.
	private static TagList Tags(bool isServer, string channelType) => new()
	{
		{ "ssh.channel.type", channelType is SshChannelTypes.SESSION or "x11" or "forwarded-tcpip" or "direct-tcpip" ? channelType : OTHER },
		{ "ssh.role", isServer ? "server" : "client" },
	};
}
