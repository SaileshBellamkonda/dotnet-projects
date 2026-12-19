// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003, GBNP0005 // the endpoint of the contract uses the experimental endpoint model and channel contract

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// The endpoint of a line protocol that is carried on a channel. It uses only types of NetTiller.Core, so the same endpoint runs over any channel provider.
/// </summary>
internal static class LineChannelEndpoint
{
	/// <summary>Creates the connect step: it opens one channel through the provider of the connection that carries the protocol.</summary>
	/// <param name="request">The channel to open.</param>
	/// <returns>The connect step.</returns>
	internal static DeviceEndpointConnect Over(DeviceChannelRequest request) => async (context, cancellationToken) =>
	{
		IDeviceChannelProvider channels = context.Channels ?? throw new DeviceUnsupportedException("The connection that carries the protocol offers no channel.");
		IDeviceChannel channel = await channels.OpenAsync(request, cancellationToken).ConfigureAwait(false);

		return new DeviceEndpointConnection(new LineChannelConnection(channel), new DeviceEndpointInfo { ServerIdentity = "line-echo" });
	};
}

/// <summary>
/// The connection of <see cref="LineChannelEndpoint"/>: one line out, one line back.
/// </summary>
/// <param name="channel">The channel, which the connection owns.</param>
internal sealed class LineChannelConnection(IDeviceChannel channel) : IAsyncDisposable
{
	private readonly StreamReader _reader = new(channel.Stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);

	/// <summary>Sends a line and reads the reply line.</summary>
	/// <param name="request">The line, without its end.</param>
	/// <param name="cancellationToken">A token that cancels the exchange.</param>
	/// <returns>The reply line.</returns>
	/// <exception cref="DeviceConnectionException">The device closed the channel without a reply.</exception>
	internal async ValueTask<string> SendAsync(string request, CancellationToken cancellationToken)
	{
		await channel.Stream.WriteAsync(Encoding.UTF8.GetBytes(request + "\n"), cancellationToken).ConfigureAwait(false);
		await channel.Stream.FlushAsync(cancellationToken).ConfigureAwait(false);

		return await _reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) ?? throw new DeviceConnectionException("The device closed the channel.");
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		_reader.Dispose();
		await channel.DisposeAsync().ConfigureAwait(false);
	}
}
