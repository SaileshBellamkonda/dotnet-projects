// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>
/// Reaches servers through a SOCKS5 proxy.
/// </summary>
/// <remarks>
/// <para>
/// A server given by name is sent to the proxy by name, so the proxy resolves it. When the proxy fails, the connect
/// fails: the server is never reached directly.
/// </para>
/// <para>
/// A name has to be a host name in its ASCII form; an international one is given as its ASCII labels. Nothing is written
/// to the proxy for a target that is not.
/// </para>
/// <para>
/// Specification: RFC 1928 sections 3 to 6; RFC 1929 section 2.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SshSocks5CarrierConnector : ISshCarrierConnector
{
	/// <summary>The name a <see cref="SshCarrierException"/> gives this layer.</summary>
	public const string LAYER_NAME = "socks5";

	private const byte VERSION = 5;
	// Gap FWD-G5.
	private const byte NO_AUTHENTICATION = 0;
	private const byte PASSWORD_METHOD = 2;
	private const byte NO_ACCEPTABLE_METHOD = 0xff;
	private const byte PASSWORD_VERSION = 1;
	private const byte CONNECT = 1;
	private const byte IPV4 = 1;
	private const byte NAME = 3;
	private const byte IPV6 = 4;

	// RFC 1929 section 2 gives each of the two a length octet.
	private const int LONGEST_FIELD = 255;

	private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private readonly ISshCarrierConnector _proxyConnector;
	private readonly EndPoint _proxy;
	private readonly string? _user;
	private readonly string? _password;
	private readonly TimeSpan _timeout;
	private readonly TimeProvider _time;
	private readonly Microsoft.Extensions.Logging.ILogger? _logger;
	private int _warned;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshSocks5CarrierConnector"/> class.
	/// </summary>
	/// <param name="options">The proxy.</param>
	/// <param name="proxyConnector">What reaches the proxy; <see langword="null"/> connects to it over TCP.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="options"/> is <see langword="null"/> or holds a setting that cannot be used, or the
	/// user name or password is empty or does not fit in 255 octets.
	/// </exception>
	public SshSocks5CarrierConnector(SshSocks5ProxyOptions options, ISshCarrierConnector? proxyConnector = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		SshProxyDial.Check(options.Proxy, options.HandshakeTimeout, options.TimeProvider, nameof(options));

		if (options.Credential is NetworkCredential credential)
		{
			_user = Field(credential.UserName, nameof(options));
			_password = Field(credential.Password, nameof(options));
		}

		_proxyConnector = proxyConnector ?? new SshTcpCarrierConnector();
		_proxy = options.Proxy;
		_timeout = options.HandshakeTimeout;
		_time = options.TimeProvider;
		_logger = options.Logger;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="target"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshCarrierException">
	/// Thrown when no proxy can be told of the target, the proxy cannot be reached, or it does not open the tunnel.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		return OpenAsync(target, cancellationToken);
	}

	private static string Field(string value, string parameter)
	{
		try
		{
			if (Strict.GetByteCount(value) is > 0 and <= LONGEST_FIELD)
			{
				return value;
			}
		}
		catch (EncoderFallbackException)
		{
			// Told apart from a bad length by nothing: the message must not show the value.
		}

		throw new ArgumentException("The user name and password of the proxy take 1 to 255 octets each.", parameter);
	}

	private async ValueTask<ISshCarrier> OpenAsync(EndPoint target, CancellationToken cancellationToken)
	{
		SshProxyTarget destination = SshProxyTarget.Of(target)
			?? throw Failed("cannot be told of this target: it takes a host name or an address, and a port", null);

		try
		{
			ISshCarrier carrier = await SshProxyDial
				.WithinAsync(token => HandshakeAsync(destination, token), _timeout, _time, Failed, cancellationToken)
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

	private async ValueTask<ISshCarrier> HandshakeAsync(SshProxyTarget destination, CancellationToken cancellationToken)
	{
		ISshCarrier carrier = await _proxyConnector.ConnectAsync(_proxy, cancellationToken).ConfigureAwait(false);

		try
		{
			await NegotiateAsync(carrier.Stream, cancellationToken).ConfigureAwait(false);
			await RequestAsync(carrier.Stream, destination, cancellationToken).ConfigureAwait(false);

			return carrier;
		}
		catch
		{
			await SshProxyDial.AbandonAsync(carrier).ConfigureAwait(false);

			throw;
		}
	}

	private async ValueTask NegotiateAsync(Stream stream, CancellationToken cancellationToken)
	{
		byte[] greeting = _user is null ? [VERSION, 1, NO_AUTHENTICATION] : [VERSION, 2, NO_AUTHENTICATION, PASSWORD_METHOD];
		await SendAsync(stream, greeting, cancellationToken).ConfigureAwait(false);
		byte[] choice = await ReadAsync(stream, 2, cancellationToken).ConfigureAwait(false);

		if (choice[0] != VERSION)
		{
			throw Failed("did not answer as a SOCKS5 proxy", null);
		}

		if (choice[1] == NO_ACCEPTABLE_METHOD)
		{
			throw Failed("accepts none of the authentication methods offered", null);
		}

		if (choice[1] == PASSWORD_METHOD && _user is not null)
		{
			SshProxyLog.AuthenticationAsked(_logger, LAYER_NAME);
			WarnOfClearText();
			await AuthenticateAsync(stream, cancellationToken).ConfigureAwait(false);
		}
		else if (choice[1] != NO_AUTHENTICATION)
		{
			throw Failed("chose an authentication method that was not offered", null);
		}
	}

	// Said once: only TCP is known not to encrypt, so a connector of the caller's own is not judged.
	private void WarnOfClearText()
	{
		if (_proxyConnector is SshTcpCarrierConnector && Interlocked.Exchange(ref _warned, 1) == 0)
		{
			SshProxyLog.CredentialInClear(_logger, LAYER_NAME);
		}
	}

	private async ValueTask AuthenticateAsync(Stream stream, CancellationToken cancellationToken)
	{
		int user = Strict.GetByteCount(_user!);
		int password = Strict.GetByteCount(_password!);
		byte[] message = new byte[3 + user + password];

		try
		{
			message[0] = PASSWORD_VERSION;
			message[1] = (byte)user;
			Strict.GetBytes(_user, message.AsSpan(2));
			message[2 + user] = (byte)password;
			Strict.GetBytes(_password, message.AsSpan(3 + user));
			await SendAsync(stream, message, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(message);
		}

		byte[] status = await ReadAsync(stream, 2, cancellationToken).ConfigureAwait(false);

		if (status[0] != PASSWORD_VERSION || status[1] != 0)
		{
			throw Failed("did not accept the user name and password", null);
		}
	}

	private async ValueTask RequestAsync(Stream stream, SshProxyTarget destination, CancellationToken cancellationToken)
	{
		byte[] address = destination.Address is IPAddress literal
			? [literal.AddressFamily == AddressFamily.InterNetwork ? IPV4 : IPV6, .. literal.GetAddressBytes()]
			: [NAME, (byte)destination.Host.Length, .. Encoding.ASCII.GetBytes(destination.Host)];
		byte[] request = [VERSION, CONNECT, 0, .. address, (byte)(destination.Port >> 8), (byte)destination.Port];
		await SendAsync(stream, request, cancellationToken).ConfigureAwait(false);
		byte[] reply = await ReadAsync(stream, 4, cancellationToken).ConfigureAwait(false);

		if (reply[0] != VERSION || reply[2] != 0)
		{
			throw Failed("sent a reply that is not one of SOCKS5", null);
		}

		if (reply[1] != 0)
		{
			throw Failed($"refused the tunnel with reply {reply[1]}", null);
		}

		// The bound address is of no use here, and is read so that the bytes behind it are the server's first.
		int length = reply[3] switch
		{
			IPV4 => 4,
			IPV6 => 16,
			NAME => (await ReadAsync(stream, 1, cancellationToken).ConfigureAwait(false))[0],
			_ => throw Failed("sent an address of an unknown kind", null),
		};
		_ = await ReadAsync(stream, length + 2, cancellationToken).ConfigureAwait(false);
	}

	private static async ValueTask SendAsync(Stream stream, byte[] message, CancellationToken cancellationToken)
	{
		await stream.WriteAsync(message, cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	// Exactly as much as the message has: what follows the last one is the tunnel's.
	private static async ValueTask<byte[]> ReadAsync(Stream stream, int count, CancellationToken cancellationToken)
	{
		byte[] data = new byte[count];
		await stream.ReadExactlyAsync(data, cancellationToken).ConfigureAwait(false);

		return data;
	}

	private SshCarrierException Failed(string what, Exception? cause) =>
		new($"The SOCKS5 proxy {SshProxyDial.Name(_proxy)} {what}.", cause) { Layer = LAYER_NAME };
}
