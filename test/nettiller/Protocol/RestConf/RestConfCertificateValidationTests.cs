// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests over real TLS connections that a certificate with any error is refused: by the validation of the platform and by a pin on an issuer.
/// </summary>
/// <remarks>The root is trusted through the chain policy of the handler, so that no certificate store is touched. A loopback responder serves the revocation lists.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "Each test awaits its tasks before what they use is disposed.")]
public sealed class RestConfCertificateValidationTests
{
	/// <summary>What is wrong with the certificate of the server.</summary>
	internal enum Fault
	{
		/// <summary>Nothing.</summary>
		None,

		/// <summary>The root is not one that is trusted.</summary>
		UntrustedRoot,

		/// <summary>The certificate names another host.</summary>
		WrongName,

		/// <summary>The certificate names the host in its subject only.</summary>
		CommonNameOnly,

		/// <summary>The validity period is over.</summary>
		Expired,

		/// <summary>The certificate names nowhere to ask whether it is revoked.</summary>
		UnknownRevocation,

		/// <summary>The responder that the certificate names does not answer.</summary>
		OfflineRevocation,

		/// <summary>The issuer revoked the certificate.</summary>
		Revoked,
	}

	/// <summary>
	/// Verifies that with the validation of the platform, and with a pin on an issuer, a certificate is accepted only when nothing is wrong with it.
	/// </summary>
	/// <param name="mode">The trust mode.</param>
	/// <param name="fault">The name of what is wrong.</param>
	[Theory]
	[MemberData(nameof(Cases))]
	public async Task ACertificateWithAnError_IsRefused(RestConfTrustMode mode, string fault)
	{
		Fault wrong = Enum.Parse<Fault>(fault);
		if (wrong == Fault.None)
		{
			Assert.Equal(204, await SendAsync(mode, wrong));
		}
		else
		{
			_ = await Assert.ThrowsAsync<DeviceHostKeyException>(() => SendAsync(mode, wrong));
		}
	}

	/// <summary>
	/// Verifies that the option that accepts any certificate still does.
	/// </summary>
	/// <param name="fault">The name of what is wrong.</param>
	[Theory]
	[InlineData(nameof(Fault.UntrustedRoot))]
	[InlineData(nameof(Fault.WrongName))]
	[InlineData(nameof(Fault.CommonNameOnly))]
	[InlineData(nameof(Fault.Expired))]
	[InlineData(nameof(Fault.UnknownRevocation))]
	[InlineData(nameof(Fault.Revoked))]
	public async Task TheUntrustedOption_AcceptsACertificateWithAnError(string fault) =>
		Assert.Equal(204, await SendAsync(RestConfTrustMode.System, Enum.Parse<Fault>(fault), static tls => tls.AllowUntrustedServerCertificate = true));

	/// <summary>
	/// Verifies that without the revocation check an unknown status refuses nothing.
	/// </summary>
	/// <param name="mode">The trust mode.</param>
	[Theory]
	[InlineData(RestConfTrustMode.System)]
	[InlineData(RestConfTrustMode.PinnedOnly)]
	public async Task WithoutTheRevocationCheck_AnUnknownStatusIsAccepted(RestConfTrustMode mode) =>
		Assert.Equal(204, await SendAsync(mode, Fault.UnknownRevocation, static tls => tls.CheckRevocation = false));

	/// <summary>
	/// Verifies that a self-signed certificate that signed nothing on the path, sent along by the server, does not stand in for the root: a revoked certificate stays refused under a pin on its issuer.
	/// </summary>
	/// <param name="rootAtHand">Whether the root of the path is at hand too, as when the certificate store holds it.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AnUnrelatedRoot_DoesNotHideARevocation_UnderAPinnedIssuer(bool rootAtHand)
	{
		using TestCertificates certificates = new();
		await using RevocationResponder responder = new();
		string run = Guid.NewGuid().ToString("N");
		X509Certificate2 root = certificates.Authority($"root-{run}");
		X509Certificate2 issuer = certificates.Authority($"issuer-{run}", root, lookup: responder.Address($"root-{run}"));
		X509Certificate2 leaf = certificates.Server("localhost", issuer, lookup: responder.Address($"issuer-{run}"));
		responder.Publish($"root-{run}", root);
		responder.Publish($"issuer-{run}", issuer, leaf);
		RestConfTlsOptions options = new() { TrustMode = RestConfTrustMode.PinnedOnly };
		options.ServerCertificatePins.Add(TestCertificates.Pin(issuer));
		using X509Chain sent = new();
		sent.ChainPolicy.DisableCertificateDownloads = true;
		sent.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
		_ = sent.ChainPolicy.ExtraStore.Add(issuer);
		_ = sent.ChainPolicy.ExtraStore.Add(certificates.Authority($"unrelated-{run}"));
		if (rootAtHand)
		{
			_ = sent.ChainPolicy.ExtraStore.Add(root);
		}

		_ = sent.Build(leaf);

		Assert.False(RestConfServerTrust.IsTrusted(options, "localhost", leaf, sent, SslPolicyErrors.RemoteCertificateChainErrors));
	}

	/// <summary>Gets every fault with the validation of the platform and with a pin on an issuer.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<RestConfTrustMode, string> Cases()
	{
		TheoryData<RestConfTrustMode, string> cases = [];
		foreach (Fault fault in Enum.GetValues<Fault>())
		{
			cases.Add(RestConfTrustMode.System, fault.ToString());

			// A pin is its own anchor: whether anything else vouches for the root is not asked.
			if (fault != Fault.UntrustedRoot)
			{
				cases.Add(RestConfTrustMode.PinnedOnly, fault.ToString());
			}

			cases.Add(RestConfTrustMode.SystemAndPinned, fault.ToString());
		}

		return cases;
	}

	private static async Task<int> SendAsync(RestConfTrustMode mode, Fault fault, Action<RestConfTlsOptions>? configure = null)
	{
		using TestCertificates certificates = new();
		await using RevocationResponder responder = new();
		// The platform keeps a revocation list on disk by the name of its issuer and its address, so each run takes names of its own.
		string run = Guid.NewGuid().ToString("N");
		X509Certificate2 root = certificates.Authority($"root-{run}");
		X509Certificate2 issuer = certificates.Authority($"issuer-{run}", root, lookup: responder.Address($"root-{run}"));
		X509Certificate2 leaf = certificates.Server(
			fault == Fault.WrongName ? "other.example.com" : "localhost",
			issuer,
			expired: fault == Fault.Expired,
			lookup: fault switch { Fault.UnknownRevocation => null, Fault.OfflineRevocation => responder.Address($"missing-{run}"), _ => responder.Address($"issuer-{run}") },
			commonNameOnly: fault == Fault.CommonNameOnly);
		responder.Publish($"root-{run}", root);
		responder.Publish($"issuer-{run}", issuer, fault == Fault.Revoked ? leaf : null);

		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		Task server = AnswerAsync(listener, SslStreamCertificateContext.Create(leaf, [issuer], offline: true), TestContext.Current.CancellationToken);
		RestConfOptions options = new();
		options.Tls.TrustMode = mode;
		if (mode != RestConfTrustMode.System)
		{
			options.Tls.ServerCertificatePins.Add(TestCertificates.Pin(issuer));
		}

		configure?.Invoke(options.Tls);
		using SocketsHttpHandler handler = RestConfHttpExchange.CreateHandler(options);
		X509ChainPolicy policy = handler.SslOptions.CertificateChainPolicy!;
		policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
		_ = policy.CustomTrustStore.Add(fault == Fault.UntrustedRoot ? certificates.Authority("unrelated") : root);
		using RestConfHttpExchange exchange = new(handler, options, TimeProvider.System);
		try
		{
			RestConfMessage answer = await exchange.SendAsync(
				new() { Method = HttpMethod.Get, Address = new Uri($"https://localhost:{((IPEndPoint)listener.LocalEndpoint).Port}/restconf/data"), Headers = RestConfMessage.HeadersOf() },
				TestContext.Current.CancellationToken);
			return answer.StatusCode;
		}
		finally
		{
			// A client that refuses the certificate ends the handshake, which the server sees as a failure of its own.
			_ = await Record.ExceptionAsync(() => server);
		}
	}

	private static async Task AnswerAsync(TcpListener listener, SslStreamCertificateContext certificate, CancellationToken cancellationToken)
	{
		using Socket socket = await listener.AcceptSocketAsync(cancellationToken);
		await using NetworkStream network = new(socket, ownsSocket: false);
		await using SslStream tls = new(network, leaveInnerStreamOpen: true);
		await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificateContext = certificate }, cancellationToken);
		_ = await tls.ReadAtLeastAsync(new byte[4096], 1, cancellationToken: cancellationToken);
		await tls.WriteAsync("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n"u8.ToArray(), cancellationToken);
		await tls.FlushAsync(cancellationToken);
	}

	// Serves the revocation lists over HTTP, and nothing for any other address.
	private sealed class RevocationResponder : IAsyncDisposable
	{
		private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

		private readonly ConcurrentDictionary<string, byte[]> _lists = new(StringComparer.Ordinal);

		private readonly CancellationTokenSource _stop = new();

		private readonly Task _serving;

		public RevocationResponder()
		{
			_listener.Start();
			_serving = Task.Run(ServeAsync);
		}

		public Uri Address(string name) => new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/{name}");

		public void Publish(string name, X509Certificate2 issuer, X509Certificate2? revoked = null)
		{
			CertificateRevocationListBuilder builder = new();
			if (revoked is not null)
			{
				builder.AddEntry(revoked);
			}

			DateTimeOffset now = DateTimeOffset.UtcNow;
			_lists[$"/{name}"] = builder.Build(issuer, BigInteger.One, now.AddDays(1), HashAlgorithmName.SHA256, thisUpdate: now.AddMinutes(-5));
		}

		public async ValueTask DisposeAsync()
		{
			await _stop.CancelAsync();
			await _serving;
			_listener.Dispose();
			_stop.Dispose();
		}

		private async Task ServeAsync()
		{
			try
			{
				while (true)
				{
					using Socket socket = await _listener.AcceptSocketAsync(_stop.Token);
					await using NetworkStream stream = new(socket, ownsSocket: false);
					using StreamReader reader = new(stream, Encoding.ASCII, leaveOpen: true);
					string[] request = (await reader.ReadLineAsync(_stop.Token) ?? string.Empty).Split(' ');
					while (await reader.ReadLineAsync(_stop.Token) is { Length: > 0 })
					{
					}

					byte[]? list = request.Length > 1 ? _lists.GetValueOrDefault(request[1]) : null;
					string head = list is null ? "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\n" : $"HTTP/1.1 200 OK\r\nContent-Type: application/pkix-crl\r\nContent-Length: {list.Length}\r\n";
					await stream.WriteAsync(Encoding.ASCII.GetBytes($"{head}Connection: close\r\n\r\n"), _stop.Token);
					await stream.WriteAsync(list ?? [], _stop.Token);
				}
			}
			catch (OperationCanceledException)
			{
				// The test is over.
			}
		}
	}
}
