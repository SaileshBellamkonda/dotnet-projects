// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;

namespace GoldBull.Http.Internal;

/// <summary>
/// One guard of a client: the rules it was added with, the primary handlers it makes and the connections it opens for them.
/// </summary>
internal sealed class OutboundConnector
{
	// The handlers that a guard made, so that a client whose handler was replaced is told apart.
	private static readonly ConditionalWeakTable<HttpMessageHandler, OutboundConnector> _guarded = [];

	private readonly Uri? _proxyAddress;

	private readonly OutboundGuardProxy? _proxy;

	private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve;

	private readonly Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>> _connect;

	/// <summary>Initializes a new instance of the <see cref="OutboundConnector"/> class with a copy of the options.</summary>
	/// <param name="options">The options of the guard.</param>
	/// <param name="resolve">Resolves a host name.</param>
	/// <exception cref="ArgumentException">A proxy is named without the statement that it enforces the address policy, or its address is not usable.</exception>
	public OutboundConnector(OutboundAddressGuardOptions options, Func<string, CancellationToken, Task<IPAddress[]>> resolve)
	{
		if (options.Proxy is { } proxy)
		{
			// The proxy resolves the target name, so only the statement of the operator says where a request can end.
			if (!options.ProxyEnforcesAddressPolicy)
			{
				throw new ArgumentException("A proxy is named without the statement that it enforces the address policy.", nameof(options));
			}

			// The rules for a proxy are written for an HTTP proxy. With SOCKS 4 the handler would resolve the target name itself, past the callback.
			if (!proxy.IsAbsoluteUri || (proxy.Scheme != Uri.UriSchemeHttp && proxy.Scheme != Uri.UriSchemeHttps))
			{
				throw new ArgumentException("The address of the proxy must be an absolute http or https URI.", nameof(options));
			}

			_proxyAddress = proxy;
			_proxy = new OutboundGuardProxy(proxy) { Credentials = options.ProxyCredentials };
		}

		AllowPrivate = options.AllowPrivate;
		AllowLoopback = options.AllowLoopback;
		_resolve = resolve;
		_connect = ConnectAsync;
	}

	/// <summary>Gets whether private addresses are permitted.</summary>
	public bool AllowPrivate { get; }

	/// <summary>Gets whether loopback addresses are permitted.</summary>
	public bool AllowLoopback { get; }

	/// <summary>Finds the guard that made a handler, when the handler still keeps to it.</summary>
	/// <param name="handler">The primary handler of a client.</param>
	/// <returns>The guard, or <see langword="null"/> when the handler was not made by one or a setting that the guard relies on was changed.</returns>
	public static OutboundConnector? Of(HttpMessageHandler handler) =>
		handler is SocketsHttpHandler sockets
			&& _guarded.TryGetValue(handler, out OutboundConnector? connector)
			&& ReferenceEquals(sockets.ConnectCallback, connector._connect)
			&& !sockets.AllowAutoRedirect
			&& !sockets.UseCookies
			&& (connector._proxy is null ? !sockets.UseProxy : sockets.UseProxy && ReferenceEquals(sockets.Proxy, connector._proxy))
			? connector
			: null;

	/// <summary>Makes a primary handler that keeps to this guard.</summary>
	/// <returns>The handler.</returns>
	public SocketsHttpHandler CreateHandler()
	{
		SocketsHttpHandler handler = new()
		{
			AllowAutoRedirect = false,
			UseCookies = false,

			// Without a named proxy no proxy of the environment may be used either.
			UseProxy = _proxy is not null,
			Proxy = _proxy,
			ConnectCallback = _connect,
		};
		_guarded.Add(handler, this);
		return handler;
	}

	private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
	{
		DnsEndPoint target = context.DnsEndPoint;

		// With a proxy every connection goes to the proxy, which the operator named and which may stand in the private network or on the host itself.
		bool toProxy = _proxyAddress is not null && target.Port == _proxyAddress.Port && string.Equals(target.Host, _proxyAddress.IdnHost, StringComparison.OrdinalIgnoreCase);

		IPAddress[] addresses = IPAddress.TryParse(target.Host, out IPAddress? literal)
			? [literal]
			: await _resolve(target.Host, cancellationToken).ConfigureAwait(false);
		if (addresses.Length == 0)
		{
			throw new SocketException((int)SocketError.HostNotFound);
		}

		// One blocked address refuses the name: which of them a client would use is not the choice of this code alone.
		if (Array.Exists(addresses, address => OutboundAddressGuard.IsBlocked(address, toProxy || AllowPrivate, toProxy || AllowLoopback)))
		{
			throw new OutboundAddressBlockedException();
		}

		Socket? socket = null;
		try
		{
			socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };

			// The addresses that were checked, so that no second lookup can give another one.
			await socket.ConnectAsync(addresses, target.Port, cancellationToken).ConfigureAwait(false);
			NetworkStream stream = new(socket, ownsSocket: true);
			socket = null;
			return stream;
		}
		finally
		{
			socket?.Dispose();
		}
	}
}
