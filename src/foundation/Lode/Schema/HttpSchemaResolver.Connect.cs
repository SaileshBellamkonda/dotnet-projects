// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Lode.Schema;

/// <content>The connections, which go to checked addresses only.</content>
public sealed partial class HttpSchemaResolver
{
	private static async ValueTask<Stream> OpenSocketAsync(IPEndPoint endPoint, CancellationToken cancellationToken)
	{
		Socket? socket = new(endPoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
		try
		{
			socket.NoDelay = true;
			await socket.ConnectAsync(endPoint, cancellationToken).ConfigureAwait(false);
			NetworkStream stream = new(socket, ownsSocket: true);
			socket = null;
			return stream;
		}
		finally
		{
			socket?.Dispose();
		}
	}

	// A proxy would connect in its own way, past the check of the address, so none is used.
	private SocketsHttpHandler CreateHandler()
		=> new()
		{
			UseProxy = false,
			UseCookies = false,
			AllowAutoRedirect = false,
			AutomaticDecompression = DecompressionMethods.None,
			ActivityHeadersPropagator = null,
			ConnectTimeout = TimeSpan.FromSeconds(10),
			PooledConnectionLifetime = TimeSpan.FromMinutes(1),
			ConnectCallback = ConnectAsync,
		};

	// The addresses of this lookup are the ones that are checked and connected, so no later answer can change them.
	private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
	{
		bool plain = context.InitialRequestMessage.RequestUri?.Scheme == Uri.UriSchemeHttp;
		IPAddress[] found = IPAddress.TryParse(context.DnsEndPoint.Host, out IPAddress? literal)
			? [literal]
			: await _lookup(context.DnsEndPoint.Host, cancellationToken).ConfigureAwait(false);
		if (!Array.TrueForAll(found, candidate => Permits(candidate, plain)))
		{
			throw new BlockedAddressException();
		}

		SocketException failure = new((int)SocketError.HostNotFound);
		foreach (IPAddress address in found)
		{
			try
			{
				return await _open(new IPEndPoint(AddressPolicy.Normalize(address), context.DnsEndPoint.Port), cancellationToken).ConfigureAwait(false);
			}
			catch (SocketException exception)
			{
				failure = exception;
			}
		}

		throw failure;
	}
}
