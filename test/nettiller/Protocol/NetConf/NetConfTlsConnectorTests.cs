// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The TLS connector against a server on the loopback: the handshake of RFC 7589 sections 2, 5 and 8, and how its failures are classified.</summary>
[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "The tests pin the versions whose behaviour differs.")]
public sealed class NetConfTlsConnectorTests : IDisposable
{
	private readonly NetConfTestCertificates _certificates = new();

	private readonly CancellationTokenSource _limit = new(TimeSpan.FromSeconds(60));

	public void Dispose()
	{
		_certificates.Dispose();
		_limit.Dispose();
	}

	private DeviceCredentials Credentials()
	{
		X509Certificate2 client = _certificates.Client();
		return new("netops") { ClientCertificatePem = client.ExportCertificatePem(), ClientCertificateKeyPem = NetConfTestCertificates.KeyPem(client) };
	}

	private static NetConfTlsOptions Pinned(X509Certificate2 server)
	{
		NetConfTlsOptions options = new() { TrustMode = NetConfTrustMode.PinnedOnly };
		options.ServerCertificatePins.Add(NetConfTestCertificates.Pin(server));
		return options;
	}

	private ValueTask<Stream> OpenAsync(
		NetConfTlsOptions options, int port, string host = "127.0.0.1", DeviceCredentials? credentials = null, ILogger? logger = null, TimeSpan? timeout = null, CancellationToken? cancellationToken = null) =>
		new NetConfTlsConnector(options).OpenAsync(
			host, port, credentials ?? Credentials(), timeout ?? TimeSpan.FromSeconds(30), TimeProvider.System, logger ?? NullLogger.Instance, cancellationToken ?? _limit.Token);

	[Theory]
	[InlineData(SslProtocols.Tls12, SslProtocols.Tls12 | SslProtocols.Tls13)]
	[InlineData(SslProtocols.Tls13, SslProtocols.Tls13)]
	public void TheHandshake_OffersTheFloorAndAbove_WithoutRenegotiationResumptionOrAlpn(SslProtocols minimum, SslProtocols offered)
	{
		NetConfTlsOptions options = new() { MinimumProtocol = minimum, HandshakeTimeout = TimeSpan.FromSeconds(7) };

		SslClientAuthenticationOptions handshake = NetConfTlsConnector.CreateHandshake(options, "router.example", context: null, static (_, _, _, _) => false);

		Assert.Equal("router.example", handshake.TargetHost);
		Assert.Equal(offered, handshake.EnabledSslProtocols);
		Assert.False(handshake.AllowRenegotiation);
		Assert.False(handshake.AllowTlsResume);
		Assert.Null(handshake.ApplicationProtocols);
		X509ChainPolicy policy = handshake.CertificateChainPolicy!;
		Assert.Equal(X509RevocationMode.Online, policy.RevocationMode);
		Assert.Equal(X509RevocationFlag.ExcludeRoot, policy.RevocationFlag);
		Assert.Equal(TimeSpan.FromSeconds(7), policy.UrlRetrievalTimeout);
		Assert.True(policy.DisableCertificateDownloads);
		Assert.Equal(X509VerificationFlags.NoFlag, policy.VerificationFlags);
		Assert.Equal(NetConfTestCertificates.SERVER_USAGE, Assert.Single(policy.ApplicationPolicy.Cast<System.Security.Cryptography.Oid>()).Value);
	}

	// A pinned certificate needs no list, and the path to a pinned authority is judged by the trust function.
	[Theory]
	[InlineData(NetConfTrustMode.PinnedOnly, true)]
	[InlineData(NetConfTrustMode.System, false)]
	[InlineData(NetConfTrustMode.System, true, true)]
	public void TheHandshake_AsksForNoRevocation_WhereThePlatformResultIsNotUsed(NetConfTrustMode mode, bool checkRevocation, bool untrusted = false) =>
		Assert.Equal(
			X509RevocationMode.NoCheck,
			NetConfTlsConnector.CreateHandshake(new() { TrustMode = mode, CheckRevocation = checkRevocation, AllowUntrustedServerCertificate = untrusted }, "h", context: null, static (_, _, _, _) => false).CertificateChainPolicy!.RevocationMode);

	[Fact]
	public void TheSocket_HasKeepAliveProbes()
	{
		using Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

		NetConfTlsConnector.Configure(socket, new() { KeepAliveInterval = TimeSpan.FromSeconds(17) });

		Assert.NotEqual(0, (int)socket.GetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive)!);
		Assert.Equal(17, (int)socket.GetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime)!);
		Assert.Equal(17, (int)socket.GetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval)!);
	}

	[Theory]
	[InlineData("127.0.0.1", false)]
	[InlineData("localhost", false)]
	[InlineData("[::1]", true)]
	public async Task APinnedServer_IsReachedAndGetsTheClientCertificate(string host, bool v6)
	{
		Assert.SkipUnless(!v6 || Socket.OSSupportsIPv6, "No IPv6.");
		await using NetConfTlsLoopbackFixture fixture = new(_certificates.SelfSigned(), v6 ? IPAddress.IPv6Loopback : null);

		await using Stream stream = await OpenAsync(Pinned(fixture.Certificate), fixture.Port, host);
		int read = await stream.ReadAsync(new byte[4096], _limit.Token);

		Assert.True(read > 0);
		Assert.NotNull(Assert.Single(fixture.Connections).ClientCertificate);
	}

	// The server offers an issuer that did not sign the client certificate; it is presented all the same.
	[Fact]
	public async Task TheClientCertificate_IsSentWhateverIssuersTheServerNames()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "A .NET server on Windows cannot name acceptable issuers from a list of certificates.");

		await using NetConfTlsLoopbackFixture fixture = new(_certificates.SelfSigned()) { AcceptableIssuers = [_certificates.Authority("unrelated-issuer")] };

		await using Stream stream = await OpenAsync(Pinned(fixture.Certificate), fixture.Port);
		_ = await stream.ReadAsync(new byte[4096], _limit.Token);

		Assert.NotNull(Assert.Single(fixture.Connections).ClientCertificate);
	}

	[Fact]
	public async Task AnUnpinnedServer_IsAHostKeyFailureAndGetsNoByte()
	{
		await using NetConfTlsLoopbackFixture fixture = new(_certificates.SelfSigned());

		DeviceHostKeyException failure = await Assert.ThrowsAsync<DeviceHostKeyException>(async () => await OpenAsync(Pinned(_certificates.SelfSigned()), fixture.Port));

		Assert.Equal(NetConfServerTrust.REFUSED_MESSAGE, failure.Message);
		Assert.Null(failure.InnerException);
		Assert.Empty((await fixture.EndedAsync(cancellationToken: _limit.Token)).Received.ToString());
	}

	[Fact]
	public async Task TheConfiguredServerName_IsWhatTheCertificateHasToHold()
	{
		await using NetConfTlsLoopbackFixture fixture = new(_certificates.SelfSigned(["router.example"]));
		NetConfTlsOptions options = Pinned(fixture.Certificate);
		options.TrustMode = NetConfTrustMode.System;
		options.ServerCertificatePins.Clear();
		options.AllowUntrustedServerCertificate = true;
		options.ServerName = "router.example";
		using ListLoggerProvider log = new();

		await using Stream stream = await OpenAsync(options, fixture.Port, logger: log);

		(LogLevel level, string message) = Assert.Single(log.Entries);
		Assert.Equal(LogLevel.Warning, level);
		Assert.DoesNotContain("netconf-test-server", message, StringComparison.Ordinal);
		Assert.DoesNotContain("127.0.0.1", message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task APlainTextServer_IsAConnectFailureAndGetsNoHello()
	{
		await using NetConfTlsLoopbackFixture fixture = new(_certificates.SelfSigned()) { Behaviour = NetConfTlsBehaviour.PlainText };

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await OpenAsync(Pinned(fixture.Certificate), fixture.Port));

		Assert.Null(failure.InnerException);
		Assert.DoesNotContain("hello xmlns", (await fixture.EndedAsync(cancellationToken: _limit.Token)).Received.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task AStalledHandshake_EndsAtHandshakeTimeout()
	{
		await using NetConfTlsLoopbackFixture fixture = new(_certificates.SelfSigned()) { Behaviour = NetConfTlsBehaviour.StallHandshake };
		NetConfTlsOptions options = Pinned(fixture.Certificate);
		options.HandshakeTimeout = TimeSpan.FromSeconds(1);

		_ = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(async () => await OpenAsync(options, fixture.Port));
	}

	[Fact]
	public async Task APortThatNobodyListensOn_IsAConnectFailure()
	{
		int port;
		using (TcpListener listener = new(IPAddress.Loopback, 0))
		{
			listener.Start();
			port = ((IPEndPoint)listener.LocalEndpoint).Port;
		}

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await OpenAsync(new(), port));

		Assert.Null(failure.InnerException);
		Assert.DoesNotContain("127.0.0.1", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ACancelledCall_IsCancelled()
	{
		await using NetConfTlsLoopbackFixture fixture = new(_certificates.SelfSigned()) { Behaviour = NetConfTlsBehaviour.StallHandshake };
		using CancellationTokenSource caller = new(TimeSpan.FromMilliseconds(200));

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await OpenAsync(Pinned(fixture.Certificate), fixture.Port, cancellationToken: caller.Token));
	}

	[Fact]
	public async Task MissingPemTexts_AreRefusedBeforeAnyConnection()
	{
		await using NetConfTlsLoopbackFixture fixture = new(_certificates.SelfSigned());

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await OpenAsync(Pinned(fixture.Certificate), fixture.Port, credentials: new DeviceCredentials("netops")));

		// No attempt reached the server, so it must not count toward the lockout of the account.
		Assert.False(failure.IsDeviceRefusal);
		Assert.Empty(fixture.Connections);
	}

	// Under TLS 1.2 the alert ends the handshake; under TLS 1.3 the client has finished first and it arrives on the first read (RFC 9846 sections 2 and 4.5.3).
	[Theory]
	[InlineData("-tls1_2")]
	[InlineData("-tls1_3")]
	public async Task AnAlertAboutTheClientCertificate_IsAnAuthenticationFailure(string version)
	{
		X509Certificate2 server = _certificates.SelfSigned();
		using OpenSslRefusingServer? refusing = await OpenSslRefusingServer.StartAsync(server, _certificates.Authority("netconf-other-authority"), version, _limit.Token);
		Assert.SkipUnless(refusing is not null, "No openssl command.");

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () =>
		{
			await using Stream stream = await OpenAsync(Pinned(server), refusing!.Port);
			_ = await stream.ReadAsync(new byte[4096], _limit.Token);
		});

		Assert.Equal("The NETCONF server refused the client certificate.", failure.Message);
		Assert.True(failure.IsDeviceRefusal);
		Assert.Null(failure.InnerException);
	}

	// A close without an alert proves nothing about the certificate, so it must not count toward the lockout of an account (RFC 7589 section 7 allows it).
	[Theory]
	[InlineData(SslProtocols.Tls12)]
	[InlineData(SslProtocols.Tls13)]
	public async Task ARefusalWithoutAnAlert_IsNoAuthenticationFailure(SslProtocols protocol)
	{
		await using NetConfTlsLoopbackFixture fixture = new(_certificates.SelfSigned()) { AcceptsClient = static _ => false, Protocols = protocol };

		Exception? failure = null;
		int read = -1;
		try
		{
			await using Stream stream = await OpenAsync(Pinned(fixture.Certificate), fixture.Port);
			read = await stream.ReadAsync(new byte[4096], _limit.Token);
		}
		catch (Exception ex) when (ex is DeviceConnectionException or IOException)
		{
			failure = ex;
		}

		Assert.IsNotType<DeviceAuthenticationException>(failure);
		Assert.True(read <= 0);
	}
}
