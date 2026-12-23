// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.WebSocket;

/// <summary>
/// Reaches servers through a WebSocket endpoint.
/// </summary>
/// <remarks>
/// <para>
/// The endpoint at the configured URL leads to one server, so the target of a connect does not change where the socket
/// goes. The host key still says which server answered.
/// </para>
/// <para>
/// Redirects are not followed, and no cookie is kept but those <see cref="SshWebSocketClientOptions.Configure"/> gives.
/// An instance serves any number of connects, also at once.
/// </para>
/// <para>
/// Specification: RFC 6455 sections 3 and 4.1. The subprotocol name and refusing a server that chooses none are GoldBull
/// design.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SshWebSocketCarrierConnector : ISshCarrierConnector
{
	/// <summary>The name of this layer in <see cref="SshCarrierException.Layer"/>.</summary>
	public const string LAYER_NAME = "websocket";

	// The longest a timer can be set for.
	private static readonly TimeSpan LongestTimeout = TimeSpan.FromMilliseconds(int.MaxValue);

	private readonly Uri _address;
	private readonly Action<ClientWebSocketOptions>? _configure;
	private readonly X509Certificate2Collection _roots;
	private readonly X509RevocationMode _revocation;
	private readonly TimeSpan _timeout;
	private readonly TimeProvider _time;
	private readonly ILogger? _logger;
	private int _warned;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshWebSocketCarrierConnector"/> class.
	/// </summary>
	/// <param name="options">The endpoint.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="options"/> is <see langword="null"/>, its URL is not a <c>ws</c> or <c>wss</c> one, or
	/// another setting cannot be used.
	/// </exception>
	public SshWebSocketCarrierConnector(SshWebSocketClientOptions options)
	{
		if (options?.Address is not { IsAbsoluteUri: true } address
			|| (address.Scheme != Uri.UriSchemeWs && address.Scheme != Uri.UriSchemeWss))
		{
			throw new ArgumentException("The endpoint is a ws or wss URL.", nameof(options));
		}

		ArgumentNullException.ThrowIfNull(options.TimeProvider, nameof(options));

		if (options.HandshakeTimeout <= TimeSpan.Zero || options.HandshakeTimeout > LongestTimeout)
		{
			throw new ArgumentException("The handshake time must be positive.", nameof(options));
		}

		_address = address;
		_configure = options.Configure;
		_roots = [.. options.TrustedRoots];
		_revocation = options.RevocationMode;
		_timeout = options.HandshakeTimeout;
		_time = options.TimeProvider;
		_logger = options.Logger;
	}

	/// <inheritdoc/>
	/// <remarks>The carrier knows no address of either end.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="target"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown, before anything is sent, when <see cref="SshWebSocketClientOptions.Configure"/> set a certificate
	/// validation callback.
	/// </exception>
	/// <exception cref="SshCarrierException">
	/// Thrown when the socket cannot be opened, or the server does not choose
	/// <see cref="SshWebSocketCarrier.SUB_PROTOCOL"/>. For a certificate that is refused an
	/// <c>AuthenticationException</c> is among its inner exceptions.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		return OpenAsync(cancellationToken);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the carrier owns them.")]
	private async ValueTask<ISshCarrier> OpenAsync(CancellationToken cancellationToken)
	{
		ClientWebSocket socket = new();
		HttpMessageInvoker? invoker = null;
		bool kept = false;

		try
		{
			socket.Options.AddSubProtocol(SshWebSocketCarrier.SUB_PROTOCOL);
			HttpMessageHandler handler = HandlerFor(socket.Options);

			// Without TLS, what the request says of the caller can be read on the way.
			invoker = new HttpMessageInvoker(
				_address.Scheme == Uri.UriSchemeWs ? new ClearTextWatch(handler, this) : handler,
				disposeHandler: true);
			await UpgradeAsync(socket, invoker, cancellationToken).ConfigureAwait(false);

			SshWebSocketCarrier carrier = new(socket, remoteEndPoint: null, localEndPoint: null, invoker);
			kept = true;
			SshWebSocketLog.Opened(_logger);

			return carrier;
		}
		finally
		{
			if (!kept)
			{
				socket.Dispose();
				invoker?.Dispose();
			}
		}
	}

	private async ValueTask UpgradeAsync(ClientWebSocket socket, HttpMessageInvoker invoker, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = new(_timeout, _time);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);

		try
		{
			await socket.ConnectAsync(_address, invoker, either.Token).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			cancellationToken.ThrowIfCancellationRequested();

			throw Failed(limit.IsCancellationRequested ? "did not answer in time" : "could not be used", exception);
		}

		if (socket.SubProtocol != SshWebSocketCarrier.SUB_PROTOCOL)
		{
			throw Failed("did not choose the SSH subprotocol", cause: null);
		}
	}

	private void WarnOfClearText()
	{
		if (Interlocked.Exchange(ref _warned, 1) == 0)
		{
			SshWebSocketLog.CredentialInClear(_logger);
		}
	}

	// The URL is not named: it can carry a token.
	private SshCarrierException Failed(string what, Exception? cause)
	{
		SshWebSocketLog.ConnectFailed(_logger, cause?.GetType().Name ?? nameof(SshCarrierException));

		return new SshCarrierException($"The WebSocket endpoint {what}.", cause) { Layer = LAYER_NAME };
	}

	// The connection is made by a handler of its own, which takes a set of trusted roots where the socket takes none.
	// What the socket would refuse next to such a handler moves to it.
	private SocketsHttpHandler HandlerFor(ClientWebSocketOptions settings)
	{
		IWebProxy? platformProxy = settings.Proxy;
		_configure?.Invoke(settings);

		if (settings.RemoteCertificateValidationCallback is not null)
		{
			throw new InvalidOperationException("A certificate validation callback could accept any certificate, so none is taken.");
		}

		SocketsHttpHandler handler = new()
		{
			AllowAutoRedirect = false,
			UseCookies = settings.Cookies is not null,
			Credentials = settings.UseDefaultCredentials ? CredentialCache.DefaultCredentials : settings.Credentials,
			SslOptions = new SslClientAuthenticationOptions { CertificateRevocationCheckMode = _revocation },
		};

		if (settings.Cookies is not null)
		{
			handler.CookieContainer = settings.Cookies;
		}

		if (!ReferenceEquals(settings.Proxy, platformProxy))
		{
			handler.Proxy = settings.Proxy;
			handler.UseProxy = settings.Proxy is not null;
			settings.Proxy = platformProxy;
		}

		if (settings.ClientCertificates.Count > 0)
		{
			handler.SslOptions.ClientCertificates = [.. settings.ClientCertificates];
		}

		if (_roots.Count > 0)
		{
			X509ChainPolicy policy = new()
			{
				TrustMode = X509ChainTrustMode.CustomRootTrust,
				RevocationMode = _revocation,
				RevocationFlag = X509RevocationFlag.ExcludeRoot,
			};
			policy.CustomTrustStore.AddRange(_roots);
			handler.SslOptions.CertificateChainPolicy = policy;
		}

		// A query or user part of the URL can be a token. Headers are seen when the request goes.
		if (_address.Scheme == Uri.UriSchemeWs
			&& (handler.Credentials is not null || settings.Cookies is not null || _address.Query.Length > 0 || _address.UserInfo.Length > 0))
		{
			WarnOfClearText();
		}

		settings.ClientCertificates = [];
		settings.Cookies = null;
		settings.Credentials = null;
		settings.UseDefaultCredentials = false;

		return handler;
	}

	// Reads the request as it goes out, which is where headers that were set on the socket can be seen.
	private sealed class ClearTextWatch(HttpMessageHandler inner, SshWebSocketCarrierConnector connector) : DelegatingHandler(inner)
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			if (request.Headers.Authorization is not null || request.Headers.ProxyAuthorization is not null || request.Headers.Contains("Cookie"))
			{
				connector.WarnOfClearText();
			}

			return base.SendAsync(request, cancellationToken);
		}
	}
}
