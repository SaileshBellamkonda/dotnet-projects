// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>
/// Reaches servers through an HTTP proxy with CONNECT.
/// </summary>
/// <remarks>
/// <para>
/// Nothing but the request is sent before a 2xx answer, and bytes that follow the answer's header section are the first
/// the carrier delivers. When the proxy fails, the connect fails: the server is never reached directly.
/// </para>
/// <para>
/// A server given by name is sent by name, so the proxy resolves it. The credential goes out only after the proxy asks
/// for the <c>Basic</c> scheme, once, on a new connection to it, so that no body of the refusal has to be read.
/// </para>
/// <para>
/// Specification: RFC 9110 sections 9.3.6 and 11.7; RFC 9112 sections 2.2, 3.2.3 and 4; RFC 7617 section 2.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SshHttpConnectCarrierConnector : ISshCarrierConnector
{
	/// <summary>The name a <see cref="SshCarrierException"/> gives this layer.</summary>
	public const string LAYER_NAME = "http-connect";

	private const int PROXY_AUTHENTICATION_REQUIRED = 407;

	private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private readonly ISshCarrierConnector _proxyConnector;
	private readonly EndPoint _proxy;
	private readonly string? _user;
	private readonly string? _password;
	private readonly int _maximumHeaderLength;
	private readonly TimeSpan _timeout;
	private readonly TimeProvider _time;
	private readonly ILogger? _logger;
	private int _warned;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshHttpConnectCarrierConnector"/> class.
	/// </summary>
	/// <param name="options">The proxy.</param>
	/// <param name="proxyConnector">What reaches the proxy; <see langword="null"/> connects to it over TCP.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="options"/> is <see langword="null"/> or holds a setting that cannot be used, the user
	/// name holds a colon, or the user name or password holds a control character.
	/// </exception>
	public SshHttpConnectCarrierConnector(SshHttpConnectProxyOptions options, ISshCarrierConnector? proxyConnector = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		SshProxyDial.Check(options.Proxy, options.HandshakeTimeout, options.TimeProvider, nameof(options));

		if (options.MaximumResponseHeaderLength < 1)
		{
			throw new ArgumentException("The length of the header section must be positive.", nameof(options));
		}

		if (options.Credential is NetworkCredential credential)
		{
			if (!CanBeSent(credential.UserName) || !CanBeSent(credential.Password)
				|| credential.UserName.Contains(':', StringComparison.Ordinal))
			{
				throw new ArgumentException(
					"Basic takes no control character in the user name or password, and no colon in the user name.", nameof(options));
			}

			_user = credential.UserName;
			_password = credential.Password;
		}

		_proxyConnector = proxyConnector ?? new SshTcpCarrierConnector();
		_proxy = options.Proxy;
		_maximumHeaderLength = options.MaximumResponseHeaderLength;
		_timeout = options.HandshakeTimeout;
		_time = options.TimeProvider;
		_logger = options.Logger;
	}

	/// <inheritdoc/>
	/// <remarks>A target host with a space or a control character, and port 0, are refused before anything is written.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="target"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshHttpConnectException">
	/// Thrown when no proxy can be told of the target, the proxy cannot be reached, or it does not open the tunnel.
	/// </exception>
	/// <exception cref="SshCarrierException">Thrown when a layer under the connection to the proxy fails.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		return OpenAsync(target, cancellationToken);
	}

	private static bool CanBeSent(string value)
	{
		if (value.Any(char.IsControl))
		{
			return false;
		}

		try
		{
			_ = Strict.GetByteCount(value);

			return true;
		}
		catch (EncoderFallbackException)
		{
			return false;
		}
	}

	private async ValueTask<ISshCarrier> OpenAsync(EndPoint target, CancellationToken cancellationToken)
	{
		SshProxyTarget destination = SshProxyTarget.Of(target)
			?? throw Failed("cannot be told of this target: it takes a host name or an address, and a port", null);

		try
		{
			ISshCarrier carrier = await SshProxyDial
				.WithinAsync(token => TunnelAsync(destination, token), _timeout, _time, Failed, cancellationToken)
				.ConfigureAwait(false);
			SshProxyLog.TunnelOpened(_logger, LAYER_NAME);

			return new SshProxyTunnel(carrier, target);
		}
		catch (SshCarrierException failure)
		{
			SshProxyLog.ConnectFailed(_logger, failure.Layer, (failure.InnerException ?? failure).GetType().Name);

			throw;
		}
	}

	// One request without the credential, and at most one with it, when the proxy asked for its scheme.
	private async ValueTask<ISshCarrier> TunnelAsync(SshProxyTarget destination, CancellationToken cancellationToken)
	{
		(ISshCarrier? carrier, SshHttpConnectResponse response) = await AskAsync(destination, authorize: false, cancellationToken)
			.ConfigureAwait(false);

		if (carrier is null && response.AsksForBasic && _user is not null)
		{
			SshProxyLog.AuthenticationAsked(_logger, LAYER_NAME);
			WarnOfClearText();
			(carrier, response) = await AskAsync(destination, authorize: true, cancellationToken).ConfigureAwait(false);
		}

		return carrier ?? throw new SshHttpConnectException(
			response.Status == PROXY_AUTHENTICATION_REQUIRED
				? $"The HTTP proxy {SshProxyDial.Name(_proxy)} asks for authentication that was not given or not accepted."
				: $"The HTTP proxy {SshProxyDial.Name(_proxy)} refused the tunnel with status {response.Status}.")
		{
			Layer = LAYER_NAME,
			StatusCode = response.Status,
		};
	}

	// Said once: only TCP is known not to encrypt, so a connector of the caller's own is not judged.
	private void WarnOfClearText()
	{
		if (_proxyConnector is SshTcpCarrierConnector && Interlocked.Exchange(ref _warned, 1) == 0)
		{
			SshProxyLog.CredentialInClear(_logger, LAYER_NAME);
		}
	}

	// The carrier comes back for a 2xx answer only; it is closed for every other.
	private async ValueTask<(ISshCarrier? Carrier, SshHttpConnectResponse Response)> AskAsync(
		SshProxyTarget destination,
		bool authorize,
		CancellationToken cancellationToken)
	{
		ISshCarrier carrier = await _proxyConnector.ConnectAsync(_proxy, cancellationToken).ConfigureAwait(false);
		bool kept = false;

		try
		{
			await SendAsync(carrier.Stream, destination, authorize, cancellationToken).ConfigureAwait(false);
			(SshHttpConnectResponse response, string? fault) = await SshHttpConnectResponse
				.ReadAsync(carrier.Stream, _maximumHeaderLength, cancellationToken)
				.ConfigureAwait(false);

			if (fault is not null)
			{
				throw Failed(fault, null);
			}

			// RFC 9110 section 9.3.6: any 2xx opens the tunnel, and what it says of a body means nothing.
			kept = response.Status is >= 200 and < 300;

			return (kept ? carrier : null, response);
		}
		finally
		{
			if (!kept)
			{
				await SshProxyDial.AbandonAsync(carrier).ConfigureAwait(false);
			}
		}
	}

	private async ValueTask SendAsync(Stream stream, SshProxyTarget destination, bool authorize, CancellationToken cancellationToken)
	{
		string authorization = authorize ? $"Proxy-Authorization: Basic {Encoded()}\r\n" : string.Empty;
		byte[] request = Encoding.ASCII.GetBytes(
			$"CONNECT {destination.Authority} HTTP/1.1\r\nHost: {destination.Authority}\r\n{authorization}\r\n");

		try
		{
			await stream.WriteAsync(request, cancellationToken).ConfigureAwait(false);
			await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(request);
		}
	}

	private string Encoded()
	{
		byte[] credentials = Strict.GetBytes($"{_user}:{_password}");

		try
		{
			return Convert.ToBase64String(credentials);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(credentials);
		}
	}

	private SshHttpConnectException Failed(string what, Exception? cause) =>
		new($"The HTTP proxy {SshProxyDial.Name(_proxy)} {what}.", cause) { Layer = LAYER_NAME };
}
