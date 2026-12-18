// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.NetTiller.Core.Endpoints;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; the SSH package implements it.

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>The neutral view of the channels of one SSH connection: a command is an exec channel and a forward is a direct-TCP channel. There is no service channel.</summary>
internal sealed class SshDeviceChannelProvider : IDeviceChannelProvider
{
	private const string NO_SERVICE_MESSAGE = "This SSH transport has no service channel: the SSH library behind it offers none.";

	private readonly ISshChannelProvider _channels;

	private readonly Func<bool> _isConnected;

	/// <summary>Initializes a new instance of the <see cref="SshDeviceChannelProvider"/> class.</summary>
	/// <param name="channels">The channel provider of the connection.</param>
	/// <param name="isConnected">Tells whether the connection is still up.</param>
	internal SshDeviceChannelProvider(ISshChannelProvider channels, Func<bool> isConnected)
	{
		ArgumentNullException.ThrowIfNull(channels);
		ArgumentNullException.ThrowIfNull(isConnected);

		_channels = channels;
		_isConnected = isConnected;
		Capabilities = new DeviceChannelCapabilities
		{
			SupportsCommand = channels.Capabilities.SupportsExec,
			SupportsForward = channels.Capabilities.SupportsDirectTcpIp,
			SupportsService = false,
			MaxConcurrentChannels = channels.Capabilities.MaxConcurrentChannels,
		};
	}

	/// <inheritdoc/>
	public DeviceChannelCapabilities Capabilities { get; }

	/// <inheritdoc/>
	public async ValueTask<IDeviceChannel> OpenAsync(DeviceChannelRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		IReadOnlyList<string> problems = request.Validate();
		if (problems.Count > 0)
		{
			throw new ArgumentException(string.Join(' ', problems), nameof(request));
		}

		SshChannelOptions? options = request.MaxBufferedBytes is { } limit ? new SshChannelOptions { MaxBufferedBytes = limit } : null;
		ISshChannel channel;
		switch (request.Kind)
		{
			case DeviceChannelKind.Command:
				channel = await _channels.OpenExecAsync(request.Value, options, cancellationToken).ConfigureAwait(false);
				break;
			case DeviceChannelKind.Forward:
				// The request was validated: the port is the number after the last colon.
				int colon = request.Value.LastIndexOf(':');
				int port = int.Parse(request.Value.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture);
				channel = await _channels.OpenDirectTcpIpAsync(request.Value[..colon], port, options, cancellationToken).ConfigureAwait(false);
				break;
			default:
				throw new DeviceUnsupportedException(NO_SERVICE_MESSAGE);
		}

		return new SshDeviceChannel(channel, request.Kind, _isConnected);
	}
}
