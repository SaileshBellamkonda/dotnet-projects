// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core.Features;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.NetTiller.Protocol.RestConf.Kestrel;

/// <summary>
/// What the listener of the fixture asks of a client.
/// </summary>
internal sealed record RestConfKestrelOptions
{
	/// <summary>Whether the handshake fails without a certificate of the client; any certificate is accepted.</summary>
	public bool RequireClientCertificate { get; init; }

	/// <summary>The TLS versions that the listener speaks; the system chooses when there is none.</summary>
	public SslProtocols Protocols { get; init; } = SslProtocols.None;

	/// <summary>Whether the listener speaks HTTP without TLS; it serves as usual, so that a client that reaches it is seen.</summary>
	public bool PlainHttp { get; init; }

	/// <summary>The certificate of the server, with its key; the fixture makes a self-signed one when there is none.</summary>
	public X509Certificate2? Certificate { get; init; }

	/// <summary>The issuers that are sent with the certificate.</summary>
	public X509Certificate2Collection? Chain { get; init; }
}

/// <summary>
/// A RESTCONF service on a real Kestrel listener of a free loopback port.
/// </summary>
internal sealed class RestConfKestrelFixture : IAsyncDisposable
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(15);

	private readonly ConcurrentQueue<string?> _clientCertificates = new();

	private readonly ConcurrentQueue<string[]> _headers = new();

	private readonly ConcurrentQueue<string> _protocols = new();

	private readonly X509Certificate2? _made;

	private readonly RestConfKestrelApp _app;

	private readonly WebApplication _host;

	private int _disposed;

	private RestConfKestrelFixture(RestConfKestrelOptions options)
	{
		_made = options.Certificate is null ? MakeCertificate() : null;
		Certificate = options.Certificate ?? _made!;
		_app = new(Server, _clientCertificates.Enqueue, _headers.Enqueue);
		_host = Build(options);
		_host.Run(_app.HandleAsync);
	}

	/// <summary>The device behind the listener: its data, its faults and what it received.</summary>
	public RestConfLoopbackServer Server { get; } = new(TimeProvider.System);

	public int Port { get; private set; }

	public X509Certificate2 Certificate { get; }

	/// <summary>The certificate that the client of each request presented, as its thumbprint.</summary>
	public IReadOnlyList<string?> ClientCertificates => [.. _clientCertificates];

	/// <summary>Answers every request in place of the device; null restores the device.</summary>
	public Func<HttpContext, Task>? Respond
	{
		get => _app.Respond;
		set => _app.Respond = value;
	}

	/// <summary>The protocol that ALPN settled on for each TLS connection; empty for a client that offered none.</summary>
	public IReadOnlyList<string> NegotiatedProtocols => [.. _protocols];

	/// <summary>The names of the headers of each request that reached the service.</summary>
	public IReadOnlyList<string[]> RequestHeaders => [.. _headers];

	public static async Task<RestConfKestrelFixture> StartAsync(RestConfKestrelOptions? options = null, CancellationToken cancellationToken = default)
	{
		options ??= new();
		RestConfKestrelFixture fixture = new(options);
		try
		{
			await fixture.ListenAsync(cancellationToken).ConfigureAwait(false);
			return fixture;
		}
		catch
		{
			await fixture.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>A plain client of the listener that trusts its certificate and no other.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client owns its handler.")]
	public HttpClient CreateClient(X509Certificate2? client = null, SslProtocols protocols = SslProtocols.None)
	{
		byte[] trusted = Certificate.RawData;
		SocketsHttpHandler handler = new()
		{
			AllowAutoRedirect = false,
			UseProxy = false,
			// The service listens on 127.0.0.1 only; "localhost" also means ::1, where another listener can hold the port.
			ConnectCallback = static (context, token) => ConnectLoopbackAsync(context.DnsEndPoint.Port, token),
			SslOptions = new SslClientAuthenticationOptions
			{
				EnabledSslProtocols = protocols,
				RemoteCertificateValidationCallback = (_, certificate, _, _) => certificate is not null && certificate.GetRawCertData().AsSpan().SequenceEqual(trusted),
				ClientCertificates = client is null ? null : [client],
			},
		};
		return new HttpClient(handler) { Timeout = _bound };
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the stream owns it.")]
	private static async ValueTask<Stream> ConnectLoopbackAsync(int port, CancellationToken cancellationToken)
	{
		Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
		try
		{
			await socket.ConnectAsync(IPAddress.Loopback, port, cancellationToken).ConfigureAwait(false);

			return new NetworkStream(socket, ownsSocket: true);
		}
		catch
		{
			socket.Dispose();

			throw;
		}
	}

	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 0)
		{
			// Kestrel aborts what is still in flight when the token ends the wait.
			using CancellationTokenSource limit = new(TimeSpan.FromSeconds(1));
			await _host.StopAsync(limit.Token).WaitAsync(_bound).ConfigureAwait(false);
			await _host.DisposeAsync().ConfigureAwait(false);
			_app.Dispose();
			_made?.Dispose();
		}
	}

	private WebApplication Build(RestConfKestrelOptions options)
	{
		WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new());
		_ = builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen =>
		{
			if (!options.PlainHttp)
			{
				_ = listen.UseHttps(https =>
				{
					https.ServerCertificate = Certificate;
					https.ServerCertificateChain = options.Chain;
					https.SslProtocols = options.Protocols;
					https.ClientCertificateMode = options.RequireClientCertificate ? ClientCertificateMode.RequireCertificate : ClientCertificateMode.NoCertificate;
					https.ClientCertificateValidation = static (_, _, _) => true;
				});
				_ = listen.Use(next => connection =>
				{
					ReadOnlyMemory<byte> protocol = connection.Features.Get<ITlsApplicationProtocolFeature>()?.ApplicationProtocol ?? default;
					_protocols.Enqueue(Encoding.ASCII.GetString(protocol.Span));
					return next(connection);
				});
			}
		}));

		return builder.Build();
	}

	private async Task ListenAsync(CancellationToken cancellationToken)
	{
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		either.CancelAfter(_bound);
		await _host.StartAsync(either.Token).ConfigureAwait(false);
		Port = new Uri(_host.Urls.Single()).Port;
	}

	// Made anew for each fixture and never written to disk.
	private static X509Certificate2 MakeCertificate()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new("CN=localhost", key, HashAlgorithmName.SHA256);
		SubjectAlternativeNameBuilder names = new();
		names.AddIpAddress(IPAddress.Loopback);
		names.AddDnsName("localhost");
		request.CertificateExtensions.Add(names.Build());
		request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], critical: false));

		DateTimeOffset now = DateTimeOffset.UtcNow;
		using X509Certificate2 created = request.CreateSelfSigned(now.AddHours(-1), now.AddDays(3));

		// The TLS stack of Windows needs a key that was loaded, not one that was made.
		return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), password: null);
	}
}
