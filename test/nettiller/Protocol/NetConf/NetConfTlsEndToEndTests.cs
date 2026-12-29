// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The client over a real TLS handshake with the loopback server: trust (RFC 7589 sections 5 and 6), mutual authentication (sections 2 and 7), versions (section 8) and closure (section 4).</summary>
[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "The tests pin the versions whose behaviour differs.")]
public sealed class NetConfTlsEndToEndTests : IDisposable
{
	private const string CANARY = "netconf-canary";

	private readonly NetConfTestCertificates _certificates = new();

	private readonly ListLoggerProvider _log = new();

	private readonly CancellationTokenSource _limit = new(TimeSpan.FromSeconds(60));

	public void Dispose()
	{
		_certificates.Dispose();
		_log.Dispose();
		_limit.Dispose();
	}

	private ServiceProvider Provider(Action<NetConfTlsOptions> configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseNetConfProtocol(options => configure(options.Tls));
		_ = services.AddLogging(_log);
		return services.BuildServiceProvider();
	}

	private static INetConfClient Client(ServiceProvider provider) => provider.GetRequiredService<INetConfClient>();

	private static Action<NetConfTlsOptions> Pinned(X509Certificate2 server) => tls =>
	{
		tls.TrustMode = NetConfTrustMode.PinnedOnly;
		tls.ServerCertificatePins.Add(NetConfTestCertificates.Pin(server));
	};

	private DeviceTarget Target(NetConfTlsLoopbackFixture fixture, DeviceCredentials? credentials = null) =>
		new("127.0.0.1", fixture.Port, "generic") { Credentials = credentials ?? Credentials() };

	// The PEM texts, with a line that only they hold.
	private DeviceCredentials Credentials()
	{
		X509Certificate2 client = _certificates.Client();
		return new("netops") { ClientCertificatePem = client.ExportCertificatePem(), ClientCertificateKeyPem = NetConfTestCertificates.KeyPem(client) };
	}

	private NetConfTlsLoopbackFixture Fixture() => new(_certificates.SelfSigned());

	private static void Holds(NetConfTlsLoopbackFixture fixture, string running = "<system xmlns=\"urn:example\"><name>r1</name></system>") => fixture.Server.Datastores.Load("running", running);

	[Fact]
	public async Task APinnedServer_ServesAGetConfig_AndTheSessionEndsWithCloseNotify()
	{
		await using NetConfTlsLoopbackFixture fixture = Fixture();
		Holds(fixture);
		await using (ServiceProvider provider = Provider(Pinned(fixture.Certificate)))
		{
			NetConfResult result = await Client(provider).GetConfigAsync(Target(fixture), NetConfDatastore.Running, cancellationToken: _limit.Token);
			Assert.Contains("<name>r1</name>", result.Xml, StringComparison.Ordinal);
		}

		NetConfTlsConnectionRecord record = await fixture.EndedAsync(cancellationToken: _limit.Token);
		Assert.NotNull(record.ClientCertificate);
		Assert.Contains("close-session", record.Received.ToString(), StringComparison.Ordinal);
		Assert.True(record.TrailingBytes > 0, "No close_notify arrived after the last message.");
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AServerThatIsNotTrusted_IsAHostKeyFailureAndSeesNoMessage(bool wrongPin)
	{
		await using NetConfTlsLoopbackFixture fixture = Fixture();
		await using ServiceProvider provider = Provider(wrongPin ? Pinned(_certificates.SelfSigned()) : static _ => { });
		DeviceCredentials credentials = Credentials();

		DeviceHostKeyException failure = await Assert.ThrowsAsync<DeviceHostKeyException>(() => Client(provider).GetAsync(Target(fixture, credentials), cancellationToken: _limit.Token));

		Assert.Equal(NetConfServerTrust.REFUSED_MESSAGE, failure.Message);
		Assert.Empty((await fixture.EndedAsync(cancellationToken: _limit.Token)).Received.ToString());
		NoSecretLeft(failure, credentials);
	}

	[Fact]
	public async Task TheUntrustedOptIn_ConnectsAndWarnsOncePerConnection()
	{
		await using NetConfTlsLoopbackFixture fixture = Fixture();
		await using ServiceProvider provider = Provider(static tls => tls.AllowUntrustedServerCertificate = true);

		_ = await Client(provider).ProbeAsync(Target(fixture), _limit.Token);

		_ = Assert.Single(_log.Entries, static entry => entry.Level == LogLevel.Warning);
	}

	// Revocation is on by default: a path to a pinned authority whose certificates name no list is refused, and accepted when the check is off. A server leaves its root out, so the pin is on the intermediate.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task APathToAPinnedAuthority_FollowsTheRevocationSetting(bool checkRevocation)
	{
		X509Certificate2 root = _certificates.Authority("netconf-e2e-root");
		X509Certificate2 intermediate = _certificates.Authority("netconf-e2e-intermediate", root);
		await using NetConfTlsLoopbackFixture fixture = new(_certificates.Server(intermediate));
		_ = fixture.Intermediates.Add(intermediate);
		await using ServiceProvider provider = Provider(tls =>
		{
			Pinned(intermediate)(tls);
			tls.CheckRevocation = checkRevocation;
		});

		Task<NetConfResult> read = Client(provider).GetAsync(Target(fixture), cancellationToken: _limit.Token);

		if (checkRevocation)
		{
			_ = await Assert.ThrowsAsync<DeviceHostKeyException>(() => read);
		}
		else
		{
			Assert.NotNull((await read).Xml);
		}
	}

	[Fact]
	public async Task CredentialsWithoutACertificate_AreRefusedBeforeAnyConnection()
	{
		await using NetConfTlsLoopbackFixture fixture = Fixture();
		await using ServiceProvider provider = Provider(Pinned(fixture.Certificate));

		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => Client(provider).GetAsync(Target(fixture, new("netops")), cancellationToken: _limit.Token));

		Assert.Empty(fixture.Connections);
	}

	[Theory]
	[InlineData("-tls1_2")]
	[InlineData("-tls1_3")]
	public async Task AClientCertificateThatTheServerRefusesWithAnAlert_IsAnAuthenticationFailure(string version)
	{
		X509Certificate2 server = _certificates.SelfSigned();
		using OpenSslRefusingServer? refusing = await OpenSslRefusingServer.StartAsync(server, _certificates.Authority("netconf-other-authority"), version, _limit.Token);
		Assert.SkipUnless(refusing is not null, "No openssl command.");
		await using ServiceProvider provider = Provider(Pinned(server));
		DeviceCredentials credentials = Credentials();

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => Client(provider).GetAsync(new("127.0.0.1", refusing!.Port, "generic") { Credentials = credentials }, cancellationToken: _limit.Token));

		NoSecretLeft(failure, credentials);
	}

	// A .NET server closes without an alert: nothing proves that the certificate was the reason.
	[Theory]
	[InlineData(SslProtocols.Tls12)]
	[InlineData(SslProtocols.Tls13)]
	public async Task AServerThatClosesInsteadOfNamingAReason_IsAConnectFailure(SslProtocols protocol)
	{
		await using NetConfTlsLoopbackFixture fixture = new(_certificates.SelfSigned()) { AcceptsClient = static _ => false, Protocols = protocol };
		await using ServiceProvider provider = Provider(Pinned(fixture.Certificate));

		Exception failure = await Assert.ThrowsAnyAsync<DeviceConnectionException>(() => Client(provider).GetAsync(Target(fixture), cancellationToken: _limit.Token));

		Assert.IsNotType<DeviceAuthenticationException>(failure);
		Assert.IsNotType<DeviceHostKeyException>(failure);
	}

	// Below TLS 1.2 nothing is spoken (RFC 7589 section 8, RFC 9918), and a floor of 1.3 refuses a 1.2 server.
	[Theory]
#pragma warning disable SYSLIB0039, CA5397 // the test server offers an old version to see it refused
	[InlineData(SslProtocols.Tls11, SslProtocols.Tls12)]
#pragma warning restore SYSLIB0039, CA5397
	[InlineData(SslProtocols.Tls12, SslProtocols.Tls13)]
	public async Task AnOlderVersionThanTheFloor_IsAConnectFailure(SslProtocols server, SslProtocols floor)
	{
		await using NetConfTlsLoopbackFixture fixture = new(_certificates.SelfSigned()) { Protocols = server };
		await using ServiceProvider provider = Provider(tls =>
		{
			Pinned(fixture.Certificate)(tls);
			tls.MinimumProtocol = floor;
		});

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => Client(provider).GetAsync(Target(fixture), cancellationToken: _limit.Token));

		Assert.NotNull(failure);
	}

	[Fact]
	public async Task ACertificateOfTheCaller_AuthenticatesWithoutPemTexts_AndSessionsAreNeverSharedBetweenTwoCertificates()
	{
		X509Certificate2 first = _certificates.Client("netconf-client-one");
		X509Certificate2 second = _certificates.Client("netconf-client-two");
		X509Certificate2 current = first;
		await using NetConfTlsLoopbackFixture fixture = Fixture();
		Holds(fixture);
		await using (ServiceProvider provider = Provider(tls =>
		{
			Pinned(fixture.Certificate)(tls);
			tls.ClientCertificateSelector = _ => current;
		}))
		{
			DeviceTarget target = new("127.0.0.1", fixture.Port, "generic");
			_ = await Client(provider).GetAsync(target, cancellationToken: _limit.Token);
			_ = await Client(provider).GetAsync(target, cancellationToken: _limit.Token);
			Assert.Single(fixture.Connections);

			current = second;
			_ = await Client(provider).GetAsync(target, cancellationToken: _limit.Token);
		}

		Assert.Equal([first.Thumbprint, second.Thumbprint], fixture.Connections.Select(static record => record.ClientCertificate));
		Assert.NotEqual(IntPtr.Zero, first.Handle);
		Assert.NotEqual(IntPtr.Zero, second.Handle);
	}

	private void NoSecretLeft(Exception failure, DeviceCredentials credentials)
	{
		string everything = failure + string.Join('\n', _log.Entries.Select(static entry => entry.Message));
		foreach (string pem in (string[])[credentials.ClientCertificatePem!, credentials.ClientCertificateKeyPem!])
		{
			// The second line of a PEM block is part of the secret and of nothing else.
			Assert.DoesNotContain(pem.Split('\n')[1].Trim(), everything, StringComparison.Ordinal);
		}

		Assert.DoesNotContain(CANARY, everything, StringComparison.Ordinal);
	}
}
