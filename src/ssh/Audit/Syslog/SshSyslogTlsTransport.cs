// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using GoldBull.Ssh.Carriers.Tls;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Audit.Syslog;

/// <summary>
/// Sends messages over TLS, each framed by its length in octets and a space.
/// </summary>
/// <remarks>
/// <para>
/// It connects for the first message and again after a failure or after the collector ended the connection. The
/// certificate of the collector has to chain to a trusted root and name <see cref="SshSyslogOptions.Host"/>, or match
/// one of <see cref="SshSyslogOptions.CertificateFingerprints"/>, in which case nothing else of it is checked. Disposing
/// sends <c>close_notify</c>, gives the collector two seconds to answer with its own, and then closes: a collector may
/// still be writing when the client has sent all it has, and closing under it can cost it the last message. A connect or
/// a send that takes 30 seconds is given up. Syslog has no
/// acknowledgement: a message that was sent while the connection was being lost can be lost unnoticed, which the
/// <c>sequenceId</c> shows to the collector.
/// </para>
/// <para>
/// No cipher suite policy and no TLS version is set, so the configuration of .NET and the operating system decides,
/// also whether the suite RFC 5425 section 4.2 names is offered.
/// </para>
/// <para>
/// Specification: RFC 5425 sections 4.1 to 4.4.
/// </para>
/// </remarks>
public sealed class SshSyslogTlsTransport : ISshSyslogTransport
{
	private const string SERVER_AUTHENTICATION = "1.3.6.1.5.5.7.3.1";

	private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan Closing = TimeSpan.FromSeconds(2);

	// Not disposed: it holds nothing to release, and a late call then still learns that the transport is disposed.
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "See the comment.")]
	private readonly SemaphoreSlim _gate = new(1, 1);
	private readonly string _host;
	private readonly int _port;
	private readonly ImmutableArray<(HashAlgorithmName Algorithm, ImmutableArray<byte> Hash)> _fingerprints;
	private readonly X509Certificate2Collection _roots;
	private readonly X509Certificate2? _certificate;
	private readonly X509RevocationMode _revocation;
	private readonly ISshCarrierConnector _connector;
	private readonly TimeProvider _time;
	private Connection? _connection;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="SshSyslogTlsTransport"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the settings cannot be used.</exception>
	public SshSyslogTlsTransport(SshSyslogOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		SshSyslogSettings.ThrowIfAny(SshSyslogSettings.OfCollector(options, SshSyslogTransportKind.Tls), nameof(options));

		_host = options.Host;
		_port = options.Port ?? SshSyslogSettings.TLS_PORT;
		_fingerprints =
		[
			.. options.CertificateFingerprints.Select(static text =>
			{
				_ = SshSyslogSettings.TryReadFingerprint(text, out HashAlgorithmName algorithm, out byte[] hash);

				return (algorithm, ImmutableArray.Create(hash));
			}),
		];
		_roots = [.. options.TrustedRoots];
		_certificate = options.ClientCertificate;
		_revocation = options.RevocationMode;
		_connector = options.Connector ?? new SshTcpCarrierConnector();
		_time = options.TimeProvider;
	}

	/// <summary>Makes the TLS settings a connection is set up with.</summary>
	/// <returns>A new instance each time.</returns>
	public SslClientAuthenticationOptions CreateAuthenticationOptions()
	{
		// Gap OPS-G2.
		SslClientAuthenticationOptions settings = new()
		{
			TargetHost = _host,
			CertificateRevocationCheckMode = _revocation,
			RemoteCertificateValidationCallback = (_, certificate, chain, errors) => Accepts(certificate as X509Certificate2, chain, errors),
		};

		if (_certificate is not null)
		{
			settings.ClientCertificates = [_certificate];
		}

		return settings;
	}

	/// <inheritdoc/>
	/// <exception cref="System.Security.Authentication.AuthenticationException">
	/// Thrown when the certificate of the collector is refused; nothing of the message is sent then.
	/// </exception>
	/// <exception cref="TimeoutException">Thrown when the collector does not take the message within 30 seconds.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when the transport is disposed.</exception>
	public async ValueTask SendAsync(ReadOnlyMemory<byte> message, CancellationToken cancellationToken = default)
	{
		await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			ObjectDisposedException.ThrowIf(_disposed, this);

			if (_connection is { Ended.IsCompleted: true })
			{
				await CloseAsync(orderly: true).ConfigureAwait(false);
			}

			using CancellationTokenSource limit = new(Limit, _time);
			using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);

			try
			{
				_connection ??= await ConnectAsync(either.Token).ConfigureAwait(false);
				await _connection.Tls.WriteAsync(Frame(message.Span), either.Token).ConfigureAwait(false);
				await _connection.Tls.FlushAsync(either.Token).ConfigureAwait(false);
			}
			catch (Exception exception)
			{
				// What a connection holds after a failed send is not known, so the next message gets a new one.
				await CloseAsync(orderly: false).ConfigureAwait(false);
				cancellationToken.ThrowIfCancellationRequested();

				if (limit.IsCancellationRequested)
				{
					throw new TimeoutException("The collector did not take the message in time.", exception);
				}

				throw;
			}
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _gate.WaitAsync().ConfigureAwait(false);

		try
		{
			_disposed = true;
			await CloseAsync(orderly: true).ConfigureAwait(false);
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	// MSG-LEN SP SYSLOG-MSG (RFC 5425 section 4.3).
	private static byte[] Frame(ReadOnlySpan<byte> message)
	{
		byte[] length = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{message.Length} "));

		return [.. length, .. message];
	}

	// The collector sends nothing; reading is what tells that it ended the connection, by returning or by failing.
	private static async Task ReadToEndAsync(SslStream tls, CancellationToken cancellationToken)
	{
		byte[] ignored = new byte[256];
		int read;

		do
		{
			read = await tls.ReadAsync(ignored, cancellationToken).ConfigureAwait(false);
		}
		while (read > 0);
	}

	private bool Accepts(X509Certificate2? certificate, X509Chain? sent, SslPolicyErrors errors)
	{
		if (certificate is null)
		{
			return false;
		}

		if (_fingerprints.Any(item => certificate.GetCertHash(item.Algorithm).AsSpan().SequenceEqual(item.Hash.AsSpan())))
		{
			return true;
		}

		if (errors == SslPolicyErrors.None)
		{
			return true;
		}

		// What is left to allow is a chain to one of the configured roots; a wrong name stays wrong.
		if (errors != SslPolicyErrors.RemoteCertificateChainErrors || _roots.Count == 0)
		{
			return false;
		}

		using X509Chain chain = new();
		chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
		chain.ChainPolicy.CustomTrustStore.AddRange(_roots);
		chain.ChainPolicy.RevocationMode = _revocation;
		chain.ChainPolicy.RevocationFlag = X509RevocationFlag.ExcludeRoot;
		chain.ChainPolicy.ApplicationPolicy.Add(new Oid(SERVER_AUTHENTICATION));

		foreach (X509ChainElement element in sent?.ChainElements ?? Enumerable.Empty<X509ChainElement>())
		{
			chain.ChainPolicy.ExtraStore.Add(element.Certificate);
		}

		return chain.Build(certificate);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the connection owns it.")]
	private async Task<Connection> ConnectAsync(CancellationToken cancellationToken)
	{
		ISshCarrier carrier = await _connector.ConnectAsync(new DnsEndPoint(_host, _port), cancellationToken).ConfigureAwait(false);
		SshTlsAlertStream under = new(carrier.Stream);
		SslStream tls = new(under, leaveInnerStreamOpen: true);

		try
		{
			await tls.AuthenticateAsClientAsync(CreateAuthenticationOptions(), cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await QuietlyAsync(() => under.SendHeldAsync(cancellationToken)).ConfigureAwait(false);
			await QuietlyAsync(async () => await tls.DisposeAsync().ConfigureAwait(false)).ConfigureAwait(false);
			await QuietlyAsync(async () => await carrier.DisposeAsync().ConfigureAwait(false)).ConfigureAwait(false);

			throw;
		}

		CancellationTokenSource reading = new();

		return new Connection(carrier, tls, reading, ReadToEndAsync(tls, reading.Token));
	}

	// Not orderly after a failed send, where there is nothing to wait for.
	private async Task CloseAsync(bool orderly)
	{
		if (_connection is not { } connection)
		{
			return;
		}

		_connection = null;

		// close_notify goes first (RFC 5425 section 4.4); a connection that is lost already takes none.
		await QuietlyAsync(() => connection.Tls.ShutdownAsync()).ConfigureAwait(false);

		if (orderly)
		{
			// The read ends with the close_notify of the collector, or with its end of the connection.
			await QuietlyAsync(() => connection.Ended).ConfigureAwait(false);
		}

		await connection.Reading.CancelAsync().ConfigureAwait(false);
		await QuietlyAsync(() => connection.Ended).ConfigureAwait(false);
		await QuietlyAsync(async () => await connection.Tls.DisposeAsync().ConfigureAwait(false)).ConfigureAwait(false);
		await QuietlyAsync(async () => await connection.Carrier.DisposeAsync().ConfigureAwait(false)).ConfigureAwait(false);
		connection.Reading.Dispose();
	}

	// One step of closing: a lost connection makes a step fail, at once or later, and the next steps still run.
	private static async Task QuietlyAsync(Func<Task> step)
	{
		async Task RunAsync() => await step().ConfigureAwait(false);

		await RunAsync().WaitAsync(Closing).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}

	private sealed record Connection(ISshCarrier Carrier, SslStream Tls, CancellationTokenSource Reading, Task Ended);
}
