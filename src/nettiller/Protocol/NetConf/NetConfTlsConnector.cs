// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Opens NETCONF over TLS (RFC 7589, updated by RFC 9918): a TCP connection to the host as the caller gave it, then a handshake with mutual authentication. No proxy and no environment setting is used.
/// </summary>
/// <param name="options">The TLS settings of the credential domain.</param>
/// <param name="supplied">The client certificate of the caller, which stays theirs, or <see langword="null"/> to take the PEM texts of the credentials.</param>
internal sealed class NetConfTlsConnector(NetConfTlsOptions options, X509Certificate2? supplied = null) : INetConfConnector
{
	private const string SERVER_AUTHENTICATION = "1.3.6.1.5.5.7.3.1";

	private const string CONNECT_FAILED = "The connection to the NETCONF server failed.";

	private const string HANDSHAKE_FAILED = "The TLS handshake with the NETCONF server failed.";

	private const int KEEP_ALIVE_PROBES = 3;

	public ValueTask<Stream> ConnectAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
#pragma warning disable GBNP0003 // the resolved endpoint is experimental
		string host = context.Endpoint.Host;
		int port = context.Endpoint.Port;
#pragma warning restore GBNP0003
		return OpenAsync(host, port, context.Credentials, context.ConnectionTimeout, context.TimeProvider, context.Logger, cancellationToken);
	}

	/// <summary>Connects and authenticates.</summary>
	/// <param name="host">The host name or address of the caller; an IPv6 literal may be in brackets.</param>
	/// <param name="port">The port.</param>
	/// <param name="credentials">The resolved credentials, whose PEM texts are used when the caller supplied no certificate.</param>
	/// <param name="connectionTimeout">The longest the TCP connect may take.</param>
	/// <param name="timeProvider">The clock of the time limits.</param>
	/// <param name="logger">The logger of the connect.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the duplex stream.</returns>
	/// <exception cref="DeviceHostKeyException">The server is not trusted.</exception>
	/// <exception cref="DeviceAuthenticationException">The client certificate cannot be used, or the server refused it in the handshake.</exception>
	/// <exception cref="DeviceConnectTimeoutException">The connect or the handshake took too long.</exception>
	/// <exception cref="DeviceConnectionException">The connection or the handshake failed.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned stream owns the three objects; they are disposed here when none is returned.")]
	internal async ValueTask<Stream> OpenAsync(
		string host, int port, DeviceCredentials credentials, TimeSpan connectionTimeout, TimeProvider timeProvider, ILogger logger, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		NetConfClientCertificate certificate = supplied is null ? NetConfClientCertificate.FromCredentials(credentials) : NetConfClientCertificate.FromCaller(supplied);
		TcpClient? client = null;
		SslStream? secured = null;
		bool open = false;
		try
		{
			SslStreamCertificateContext context = certificate.CreateContext();
			string address = host.Trim('[', ']');
			client = await ConnectTcpAsync(address, port, connectionTimeout, timeProvider, cancellationToken).ConfigureAwait(false);
			secured = new SslStream(client.GetStream());
			await HandshakeAsync(secured, options.ServerName?.Trim('[', ']') ?? address, context, timeProvider, logger, cancellationToken).ConfigureAwait(false);
			open = true;
			return new NetConfTlsConnection(secured, client, certificate, timeProvider);
		}
		finally
		{
			if (!open)
			{
				if (secured is not null)
				{
					await secured.DisposeAsync().ConfigureAwait(false);
				}

				client?.Dispose();
				certificate.Dispose();
			}
		}
	}

	/// <summary>Makes the settings of one handshake.</summary>
	/// <param name="options">The TLS settings.</param>
	/// <param name="targetHost">The name that the certificate of the server has to hold.</param>
	/// <param name="context">The client certificate.</param>
	/// <param name="validate">The check of the server.</param>
	/// <returns>The settings.</returns>
	[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "RFC 7589 section 8 requires TLS 1.2 or later, so the versions are named.")]
	internal static SslClientAuthenticationOptions CreateHandshake(NetConfTlsOptions options, string targetHost, SslStreamCertificateContext? context, RemoteCertificateValidationCallback validate)
	{
		// The platform judges revocation only where its result is used; a path to a pinned authority is judged by the trust check, and a matching pin needs none.
		bool checkRevocation = options.CheckRevocation && options.TrustMode != NetConfTrustMode.PinnedOnly && !options.AllowUntrustedServerCertificate;
		X509ChainPolicy policy = new()
		{
			RevocationMode = checkRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck,
			RevocationFlag = X509RevocationFlag.ExcludeRoot,
			UrlRetrievalTimeout = options.HandshakeTimeout,
			DisableCertificateDownloads = true,
		};
		_ = policy.ApplicationPolicy.Add(new Oid(SERVER_AUTHENTICATION));

		return new SslClientAuthenticationOptions
		{
			TargetHost = targetHost,
			EnabledSslProtocols = options.MinimumProtocol == SslProtocols.Tls13 ? SslProtocols.Tls13 : SslProtocols.Tls12 | SslProtocols.Tls13,
			AllowRenegotiation = false,
			AllowTlsResume = false,
			ClientCertificateContext = context,
			CertificateChainPolicy = policy,
			RemoteCertificateValidationCallback = validate,
		};
	}

	/// <summary>Sets the options of the socket.</summary>
	/// <param name="socket">The socket.</param>
	/// <param name="options">The TLS settings.</param>
	internal static void Configure(Socket socket, NetConfTlsOptions options)
	{
		socket.NoDelay = true;
		if (!options.KeepAlive)
		{
			return;
		}

		int seconds = (int)Math.Ceiling(options.KeepAliveInterval.TotalSeconds);
		socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
		socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, seconds);
		socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, seconds);
		socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, KEEP_ALIVE_PROBES);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client is returned, or disposed when it does not connect.")]
	private async Task<TcpClient> ConnectTcpAsync(string host, int port, TimeSpan limit, TimeProvider timeProvider, CancellationToken cancellationToken)
	{
		TcpClient client = new();
		bool connected = false;
		using CancellationTokenSource timeout = new(limit, timeProvider);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
		try
		{
			await client.ConnectAsync(host, port, linked.Token).ConfigureAwait(false);
			Configure(client.Client, options);
			connected = true;
			return client;
		}
		catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			throw new DeviceConnectTimeoutException("The connection to the NETCONF server did not open in time.");
		}
		catch (Exception ex) when (ex is SocketException or IOException or ArgumentException)
		{
			throw new DeviceConnectionException(CONNECT_FAILED);
		}
		finally
		{
			if (!connected)
			{
				client.Dispose();
			}
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Every failure of a handshake becomes one of the fixed exceptions of the library, without the text or the cause.")]
	private async Task HandshakeAsync(SslStream secured, string name, SslStreamCertificateContext context, TimeProvider timeProvider, ILogger logger, CancellationToken cancellationToken)
	{
		bool refused = false;
		bool Validate(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
		{
			bool trusted;
			try
			{
				trusted = NetConfServerTrust.IsTrusted(options, name, certificate as X509Certificate2, chain, errors);
			}
			catch (Exception)
			{
				// A certificate that cannot be read is not trusted.
				trusted = false;
			}

			refused = !trusted;
			if (trusted && options.AllowUntrustedServerCertificate)
			{
				NetConfLog.UntrustedServerCertificateAllowed(logger);
			}

			return trusted;
		}

		using CancellationTokenSource timeout = new(options.HandshakeTimeout, timeProvider);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
		try
		{
			await secured.AuthenticateAsClientAsync(CreateHandshake(options, name, context, Validate), linked.Token).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			cancellationToken.ThrowIfCancellationRequested();

			// Only the trust check says that the server is not trusted. An alert about a certificate can only be about ours; under TLS 1.2 it ends the handshake before the platform has had the certificate of the server judged.
			throw refused ? NetConfServerTrust.Refusal()
				: timeout.IsCancellationRequested ? new DeviceConnectTimeoutException("The TLS handshake of the NETCONF server did not finish in time.")
				: NetConfTlsAlert.RefusesTheClientCertificate(ex) ? NetConfTlsAlert.Refusal()
				: new DeviceConnectionException(HANDSHAKE_FAILED);
		}
	}
}
