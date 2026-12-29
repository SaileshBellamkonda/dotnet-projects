// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

using GoldBull.NetTiller.Protocol.RestConf.Kestrel;

using Microsoft.Extensions.Logging;

using static GoldBull.NetTiller.Protocol.RestConf.RestConfEndToEnd;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of what the client does with TLS, against a real Kestrel service.
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The fixtures and harnesses are disposed by their declarations.")]
public sealed class RestConfTlsEndToEndTests : IDisposable
{
	private readonly TestCertificates _certificates = new();

	/// <inheritdoc/>
	public void Dispose() => _certificates.Dispose();

	/// <summary>
	/// Verifies that a certificate that is pinned connects, and that the request is served.
	/// </summary>
	[Fact]
	public async Task APinnedCertificate_Connects()
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		await using RestConfContractHarness harness = Harness(Pinned(TestCertificates.Pin(fixture.Certificate)));

		RestConfResponse response = await GetAsync(harness, fixture);

		Assert.Equal(200, response.StatusCode);
		_ = Assert.Single(fixture.Server.Received);
	}

	/// <summary>
	/// Verifies that a certificate with another pin is refused as a rejected identity, and that nothing reached the service.
	/// </summary>
	[Fact]
	public async Task AWrongPin_IsARejectedIdentity_AndNothingIsSent()
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		await using RestConfContractHarness harness = Harness(Pinned(TestCertificates.Pin(_certificates.SelfSigned("127.0.0.1"))));

		_ = await Assert.ThrowsAsync<DeviceHostKeyException>(() => GetAsync(harness, fixture));

		Assert.Empty(fixture.Server.Received);
	}

	/// <summary>
	/// Verifies that the system store alone refuses a self-signed certificate: the default fails closed.
	/// </summary>
	[Fact]
	public async Task TheSystemStore_RefusesASelfSignedCertificate()
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		await using RestConfContractHarness harness = Harness();

		_ = await Assert.ThrowsAsync<DeviceHostKeyException>(() => GetAsync(harness, fixture));

		Assert.Empty(fixture.Server.Received);
	}

	/// <summary>
	/// Verifies that the switch for an untrusted certificate connects, and warns once for the connection.
	/// </summary>
	[Fact]
	public async Task AnUntrustedCertificate_CanBeAllowed_AndIsWarnedOf()
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		await using RestConfContractHarness harness = Harness(static options => options.Tls.AllowUntrustedServerCertificate = true);

		RestConfResponse response = await GetAsync(harness, fixture);

		Assert.Equal(200, response.StatusCode);
		RecordedLogEntry warning = Assert.Single(harness.Sinks.LogEntries, static entry => entry.EventId == 7202);
		Assert.Equal(LogLevel.Warning, warning.Level);
		Assert.DoesNotContain(CANARY_PASSWORD, warning.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the pin of an issuer that is sent with the certificate accepts a certificate of it that names the host.
	/// </summary>
	[Fact]
	public async Task AnIssuerPin_OverTheRealChain_IsAccepted()
	{
		(RestConfKestrelOptions options, X509Certificate2 issuer) = Chained("127.0.0.1");
		await using RestConfKestrelFixture fixture = await StartAsync(options);
		await using RestConfContractHarness harness = Harness(PinnedIssuer(issuer));

		Assert.Equal(200, (await GetAsync(harness, fixture)).StatusCode);
	}

	/// <summary>
	/// Verifies that the pin of an issuer does not accept a certificate of it that names another host.
	/// </summary>
	[Fact]
	public async Task AnIssuerPin_DoesNotAcceptACertificateOfAnotherName()
	{
		(RestConfKestrelOptions options, X509Certificate2 issuer) = Chained("other.invalid");
		await using RestConfKestrelFixture fixture = await StartAsync(options);
		await using RestConfContractHarness harness = Harness(PinnedIssuer(issuer));

		_ = await Assert.ThrowsAsync<DeviceHostKeyException>(() => GetAsync(harness, fixture));

		Assert.Empty(fixture.Server.Received);
	}

	// The server leaves its root out, so the revocation of its certificates cannot be checked.
	private static Action<RestConfOptions> PinnedIssuer(X509Certificate2 issuer) => options =>
	{
		Pinned(TestCertificates.Pin(issuer))(options);
		options.Tls.CheckRevocation = false;
	};

	private (RestConfKestrelOptions Options, X509Certificate2 Issuer) Chained(string name)
	{
		X509Certificate2 root = _certificates.Authority("root");
		X509Certificate2 issuer = _certificates.Authority("issuer", root);
		return (new() { Certificate = _certificates.Server(name, issuer), Chain = [issuer] }, issuer);
	}

	/// <summary>
	/// Verifies that a client certificate is presented, and that a service that requires one serves the client.
	/// </summary>
	[Fact]
	public async Task AClientCertificate_IsPresentedAndAccepted()
	{
		await using RestConfKestrelFixture fixture = await StartAsync(new() { RequireClientCertificate = true });
		X509Certificate2 client = _certificates.Client("netops");
		await using RestConfContractHarness harness = Harness(options =>
		{
			Pinned(TestCertificates.Pin(fixture.Certificate))(options);
			options.AuthenticationMode = RestConfAuthenticationMode.Certificate;
		});
		DeviceCredentials credentials = new() { ClientCertificatePem = client.ExportCertificatePem(), ClientCertificateKeyPem = TestCertificates.KeyPem(client) };

		RestConfResponse response = await GetAsync(harness, fixture, credentials);

		Assert.Equal(200, response.StatusCode);
		Assert.Equal([client.Thumbprint], fixture.ClientCertificates.Distinct());
	}

	/// <summary>
	/// Verifies that a service that requires a client certificate refuses a client that has none, with nothing served.
	/// The handshake of TLS 1.3 ends on the client at its first read, that of TLS 1.2 in the handshake itself: both are a failed connection to the client, and
	/// neither is an authentication failure, since the service gave no answer.
	/// </summary>
	[Theory]
	[InlineData(SslProtocols.Tls12)]
	[InlineData(SslProtocols.Tls13)]
	[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "The test is about the version.")]
	public async Task AMissingClientCertificate_IsAFailedConnection(SslProtocols protocols)
	{
		await using RestConfKestrelFixture fixture = await StartAsync(new() { RequireClientCertificate = true, Protocols = protocols });
		await using RestConfContractHarness harness = Harness(Pinned(TestCertificates.Pin(fixture.Certificate)));

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => GetAsync(harness, fixture));

		Assert.DoesNotContain(CANARY_PASSWORD, failure.ToString(), StringComparison.Ordinal);
		Assert.Empty(fixture.Server.Received);
	}

	/// <summary>
	/// Verifies that a service that speaks TLS 1.1 only is refused by the client. A system that cannot speak it either is told apart by a plain client that tries.
	/// </summary>
	[Fact]
	[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "The test is about the version.")]
	[SuppressMessage("Security", "CA5397:Do not use deprecated SslProtocols values", Justification = "The test is about the version.")]
#pragma warning disable SYSLIB0039 // TLS 1.1 is what the test refuses
	public async Task TlsOnePointOne_IsRefused()
	{
		RestConfKestrelFixture fixture;
		try
		{
			fixture = await StartAsync(new() { Protocols = SslProtocols.Tls11 });
		}
		catch (Exception ex) when (ex is NotSupportedException or AuthenticationException or InvalidOperationException)
		{
			Assert.Skip("This system cannot serve TLS 1.1.");
			return;
		}

		await using (fixture)
		{
			using HttpClient old = fixture.CreateClient(protocols: SslProtocols.Tls11);
			bool served;
			try
			{
				_ = await old.GetStringAsync(new Uri($"https://127.0.0.1:{fixture.Port}/restconf"), Token);
				served = true;
			}
			catch (HttpRequestException)
			{
				served = false;
			}

			Assert.SkipUnless(served, "This system cannot speak TLS 1.1.");
			await using RestConfContractHarness harness = Harness(Pinned(TestCertificates.Pin(fixture.Certificate)));
			int before = fixture.Server.Received.Count;

			_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => GetAsync(harness, fixture));

			Assert.Equal(before, fixture.Server.Received.Count);
		}
	}

#pragma warning restore SYSLIB0039

	/// <summary>
	/// Verifies that a service without TLS is refused, and that nothing reached it.
	/// </summary>
	[Fact]
	public async Task AClearTextService_IsRefused_AndNothingIsSent()
	{
		await using RestConfKestrelFixture fixture = await StartAsync(new() { PlainHttp = true });
		await using RestConfContractHarness harness = Harness(Pinned(TestCertificates.Pin(_certificates.SelfSigned("127.0.0.1"))));

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => GetAsync(harness, fixture));

		Assert.Empty(fixture.Server.Received);
	}

	/// <summary>
	/// Verifies that a redirect is not followed, and that the second service sees neither a request nor the credential. Both are trusted, so that only the client stops the redirect.
	/// </summary>
	[Fact]
	public async Task ARedirect_IsNotFollowed_AndTheCredentialStaysHome()
	{
		await using RestConfKestrelFixture first = await StartAsync();
		await using RestConfKestrelFixture second = await StartAsync();
		first.Server.Faults.Add(new(Loopback.RestConfFaultKind.Redirect, 302, $"https://127.0.0.1:{second.Port}/restconf/data/ex:interfaces"));
		await using RestConfContractHarness harness = Harness(Pinned(TestCertificates.Pin(first.Certificate), TestCertificates.Pin(second.Certificate)));

		Exception? outcome = await Record.ExceptionAsync(() => GetAsync(harness, first));

		Assert.NotNull(outcome);
		Assert.Empty(second.Server.Received);
		Assert.DoesNotContain(CANARY_PASSWORD, outcome.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(second.Server.Received, static request => request.Authorization is not null);
	}

	/// <summary>
	/// Verifies that a request carries no trace or baggage header, and starts no span of the HTTP stack, even inside a span of the caller.
	/// </summary>
	[Fact]
	public async Task ARequest_CarriesNoTraceOrBaggageHeaderAndStartsNoHttpSpan()
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		await using RestConfContractHarness harness = Harness(Pinned(TestCertificates.Pin(fixture.Certificate)));
		List<string> spans = [];
		using ActivityListener listener = new()
		{
			ShouldListenTo = static _ => true,
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,

			// The tests of other classes run beside this one, and their requests start spans too: only those to this service count.
			ActivityStopped = activity =>
			{
				lock (spans)
				{
					spans.Add($"{activity.Source.Name}:{activity.GetTagItem("server.port")}");
				}
			},
		};
		ActivitySource.AddActivityListener(listener);
		using ActivitySource caller = new("RestConfEndToEnd.Caller");
		using Activity? parent = caller.StartActivity("caller");
		Activity.Current!.AddBaggage("canary", "restconf-canary-baggage");

		_ = await GetAsync(harness, fixture);

		string[] names = [.. fixture.RequestHeaders.SelectMany(static headers => headers)];
		Assert.NotEmpty(names);
		Assert.DoesNotContain(names, static name => name.Equals("traceparent", StringComparison.OrdinalIgnoreCase) || name.Equals("tracestate", StringComparison.OrdinalIgnoreCase) || name.Equals("baggage", StringComparison.OrdinalIgnoreCase) || name.Equals("Request-Id", StringComparison.OrdinalIgnoreCase));
		lock (spans)
		{
			Assert.DoesNotContain(spans, span => span.StartsWith("System.Net.Http", StringComparison.Ordinal) && span.EndsWith($":{fixture.Port}", StringComparison.Ordinal));
		}
	}
}
