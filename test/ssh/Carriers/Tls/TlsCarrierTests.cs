// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>
/// SSH inside TLS, over in-memory carriers: what each side checks before SSH sends its first byte.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The carrier on top owns the one under it.")]
public sealed partial class TlsCarrierTests : IDisposable
{
	private const string IDENTIFICATION = "SSH-2.0-";
	private const string ADDRESS = "192.0.2.10";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly X509Certificate2 _authority = TestCertificates.Authority();

	public TlsCarrierTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	private static DnsEndPoint Server => new(PeerSshServer.HOST, 22);

	private static IPEndPoint ServerAddress => new(IPAddress.Parse(ADDRESS), 22);

	[Fact]
	[Trait("Case", "TC-CARRIER-007")]
	public async Task TrustedCertificate_CarriesSshInsideTlsAndTheHostKeyIsStillJudged()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);
		await using PeerSshServer server = new();
		(ISshCarrier client, TappedCarrier wire, Task<ISshCarrier> serve) = await StartAsync(certificate, Options());
		await using ISshCarrier accepted = await serve;
		CountingVerifier verifier = new(SshHostKeyDecision.Trusted);
		Task<SshConnection> session = server.AcceptAsync(accepted, Token);

		await using SshTransport transport = await SshTransport.ConnectAsync(client, server.ClientOptions(verifier), Token);

		Assert.Equal(1, verifier.Calls);
		Assert.DoesNotContain(IDENTIFICATION, Encoding.Latin1.GetString(wire.CopySeen()), StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-008")]
	public async Task ExpiredCertificate_FailsBeforeAnySshByte()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority, firstDay: -10, lastDay: -5);

		await AssertRefusedAsync(certificate, Options());
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-009")]
	public async Task CertificateOfAnotherHost_FailsBeforeAnySshByte()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority, host: "other.example");

		await AssertRefusedAsync(certificate, Options());
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-010")]
	public async Task CertificateOfAnUntrustedRoot_FailsBeforeAnySshByte()
	{
		using X509Certificate2 stranger = TestCertificates.Authority();
		using X509Certificate2 certificate = TestCertificates.Server(stranger);

		await AssertRefusedAsync(certificate, Options());
	}

	// The client trusts the root alone, so the server has to send what lies between that and its certificate.
	[Fact]
	[Trait("Case", "TC-CARRIER-007")]
	public async Task IntermediateCertificatesOfTheServer_CompleteTheChain()
	{
		using X509Certificate2 intermediate = TestCertificates.Intermediate(_authority);
		using X509Certificate2 published = X509CertificateLoader.LoadCertificate(intermediate.Export(X509ContentType.Cert));
		using X509Certificate2 certificate = TestCertificates.Server(intermediate);
		SshTlsServerOptions server = new() { Certificate = certificate };

		await AssertRefusedAsync(certificate, Options());

		server.IntermediateCertificates.Add(published);
		await AssertAcceptedAsync(certificate, Options(), Server, server);
	}

	// With no root of its own named, a client trusts those of the system, which the test root is not one of.
	[Fact]
	[Trait("Case", "TC-CARRIER-010")]
	public async Task DefaultSettings_DoNotTrustAPrivateRoot()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);

		await AssertRefusedAsync(certificate, new SshTlsClientOptions { RevocationMode = X509RevocationMode.NoCheck });
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-010")]
	public async Task CertificateThatIsNotForServers_FailsBeforeAnySshByte()
	{
		using X509Certificate2 certificate = TestCertificates.ClientNaming(_authority, PeerSshServer.HOST);

		await AssertRefusedAsync(certificate, Options());
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-009")]
	public async Task AddressThatIsDialled_HasToBeInTheCertificate()
	{
		using X509Certificate2 named = TestCertificates.Server(_authority);
		using X509Certificate2 addressed = TestCertificates.Server(_authority, host: ADDRESS);

		await AssertRefusedAsync(named, Options(), ServerAddress);
		await AssertAcceptedAsync(addressed, Options(), ServerAddress);
	}

	// A mapped address is the IPv4 address it stands for, as everywhere else in the libraries.
	[Fact]
	[Trait("Case", "TC-CARRIER-009")]
	public async Task MappedAddress_IsCheckedAsTheAddressItStandsFor()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority, host: ADDRESS);

		await AssertAcceptedAsync(certificate, Options(), new IPEndPoint(IPAddress.Parse(ADDRESS).MapToIPv6(), 22));
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-009")]
	public async Task ExpectedName_ReplacesTheOneDialled()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);
		SshTlsClientOptions options = Options();
		options.TargetHost = PeerSshServer.HOST;
		await AssertAcceptedAsync(certificate, options, ServerAddress);

		options.TargetHost = "other.example";
		await AssertRefusedAsync(certificate, options);
	}

	// An empty name would turn the check of the name off, so nothing is opened without one.
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData(".")]
	[InlineData("..")]
	[Trait("Case", "TC-CARRIER-009")]
	public void ExpectedNameThatIsNone_IsRefused(string name)
	{
		SshTlsClientOptions options = Options();
		options.TargetHost = name;

		Assert.Throws<ArgumentException>(() => new SshTlsCarrierConnector(options));
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-009")]
	public async Task TargetWithoutAName_FailsBeforeAnythingIsOpened()
	{
		UnreachedConnector inner = new();
		SshTlsCarrierConnector connector = new(Options(), inner);

		foreach (EndPoint target in (EndPoint[])[new DnsEndPoint(".", 22), new DnsEndPoint(" ", 22), new UnixDomainSocketEndPoint("agent.sock")])
		{
			SshCarrierException failed = await Assert.ThrowsAsync<SshCarrierException>(() => connector.ConnectAsync(target, Token).AsTask());

			Assert.Equal(SshTlsCarrierConnector.LAYER_NAME, failed.Layer);
		}

		Assert.Equal(0, inner.Calls);
		await Assert.ThrowsAsync<ArgumentNullException>(() => connector.ConnectAsync(null!, Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-011")]
	public async Task UnknownHostKey_FailsBehindATrustedCertificate()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);
		await using PeerSshServer server = new();
		(ISshCarrier client, _, Task<ISshCarrier> serve) = await StartAsync(certificate, Options());
		await using ISshCarrier accepted = await serve;
		CountingVerifier verifier = new(SshHostKeyDecision.Unknown);
		Task<SshConnection> session = server.AcceptAsync(accepted, Token);

		SshDisconnectedException failed = await Assert.ThrowsAsync<SshDisconnectedException>(
			() => SshTransport.ConnectAsync(client, server.ClientOptions(verifier), Token).AsTask());
		SshDisconnectedException told = await Assert.ThrowsAsync<SshDisconnectedException>(() => session);

		Assert.Equal(SshDisconnectReason.HostKeyNotVerifiable, failed.Disconnect?.Reason);
		Assert.Equal(SshDisconnectReason.HostKeyNotVerifiable, told.Disconnect?.Reason);
		Assert.Equal(1, verifier.Calls);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-007")]
	public async Task ClientCertificateOfATrustedRoot_IsTaken()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);
		using X509Certificate2 presented = TestCertificates.Client(_authority);
		SshTlsClientOptions options = Options();
		options.ClientCertificates.Add(presented);

		await AssertAcceptedAsync(certificate, options, Server, RequiringClientCertificate(certificate));
	}

	// The roots of the system include public ones, so without roots of its own anyone's certificate would do.
	[Fact]
	[Trait("Case", "TC-CARRIER-010")]
	public void ClientCertificateRequiredWithoutRootsToJudgeItBy_IsRefused()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);
		SshTlsServerOptions options = new() { Certificate = certificate, RequireClientCertificate = true };

		Assert.Throws<ArgumentException>(() => new SshTlsCarrierLayer(options));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CARRIER-010")]
	public async Task ClientWithoutAnAcceptableCertificate_IsNotServed(bool offersOneOfAStranger)
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);
		using X509Certificate2 stranger = TestCertificates.Authority();
		using X509Certificate2 presented = TestCertificates.Client(stranger);
		SshTlsClientOptions options = Options();

		if (offersOneOfAStranger)
		{
			options.ClientCertificates.Add(presented);
		}

		InMemoryCarrierConnector network = new();
		Task<ISshCarrier> connect = new SshTlsCarrierConnector(options, network).ConnectAsync(Server, Token).AsTask();
		InMemoryCarrier wire = await network.AcceptAsync(Token);
		Task<ISshCarrier> serve = new SshTlsCarrierLayer(RequiringClientCertificate(certificate)).AcceptAsync(wire, Token).AsTask();

		SshCarrierException failed = await Assert.ThrowsAsync<SshCarrierException>(() => serve);

		Assert.Equal(SshTlsCarrierConnector.LAYER_NAME, failed.Layer);
		Assert.IsType<AuthenticationException>(failed.InnerException);

		// In TLS 1.3 the client is done before the server has judged its certificate, so it may learn on its first read.
		await AssertNothingArrivesAsync(connect);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-006")]
	public async Task HandshakeThatTheServerDoesNotAnswer_EndsAtItsTime()
	{
		ManualTimeProvider time = new();
		SshTlsClientOptions options = Options();
		options.TimeProvider = time;
		InMemoryCarrierConnector network = new();
		Task<ISshCarrier> connect = new SshTlsCarrierConnector(options, network).ConnectAsync(Server, Token).AsTask();
		InMemoryCarrier silent = await network.AcceptAsync(Token);
		await silent.Stream.ReadExactlyAsync(new byte[5], Token);

		time.Advance(TimeSpan.FromSeconds(30));
		SshCarrierException failed = await Assert.ThrowsAsync<SshCarrierException>(() => connect);

		Assert.Equal(SshTlsCarrierConnector.LAYER_NAME, failed.Layer);
		await AssertClosedAsync(silent);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-006")]
	public async Task HandshakeThatTheClientDoesNotStart_EndsAtItsTime()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);
		ManualTimeProvider time = new();
		(InMemoryCarrier silent, InMemoryCarrier accepted) = InMemoryCarrier.CreatePair();
		SshTlsCarrierLayer layer = new(new SshTlsServerOptions { Certificate = certificate, TimeProvider = time });
		Task<ISshCarrier> serve = layer.AcceptAsync(accepted, Token).AsTask();

		time.Advance(TimeSpan.FromSeconds(30));
		SshCarrierException failed = await Assert.ThrowsAsync<SshCarrierException>(() => serve);

		Assert.Equal(SshTlsCarrierConnector.LAYER_NAME, failed.Layer);
		await AssertClosedAsync(silent);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CARRIER-006")]
	public async Task CancelledHandshake_StaysACancellationAndClosesTheCarrierUnderIt(bool server)
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
		InMemoryCarrierConnector network = new();
		(InMemoryCarrier other, InMemoryCarrier accepted) = InMemoryCarrier.CreatePair();
		Task<ISshCarrier> pending;

		if (server)
		{
			pending = new SshTlsCarrierLayer(new SshTlsServerOptions { Certificate = certificate }).AcceptAsync(accepted, cancel.Token).AsTask();
		}
		else
		{
			pending = new SshTlsCarrierConnector(Options(), network).ConnectAsync(Server, cancel.Token).AsTask();
			other = await network.AcceptAsync(Token);
			await other.Stream.ReadExactlyAsync(new byte[5], Token);
		}

		await cancel.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
		await AssertClosedAsync(other);
	}

	// TLS names only its own failures: what is under it keeps its name.
	[Fact]
	[Trait("Case", "TC-CARRIER-006")]
	public async Task FailureUnderTls_IsPassedOn()
	{
		SshCarrierException below = new("The TCP connection could not be opened.") { Layer = SshTcpCarrierConnector.LAYER_NAME };
		SshTlsCarrierConnector connector = new(Options(), new UnreachedConnector(below));

		Assert.Same(below, await Assert.ThrowsAsync<SshCarrierException>(() => connector.ConnectAsync(Server, Token).AsTask()));
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-006")]
	public async Task FailedHandshake_IsLoggedWithoutNamesOrCertificates()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority, host: "other.example");
		RecordingLogger logger = new();
		SshTlsClientOptions options = Options();
		options.Logger = logger;

		await AssertRefusedAsync(certificate, options);

		Assert.Contains("AuthenticationException", logger.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("example", logger.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(certificate.Thumbprint, logger.Text, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-007")]
	public void SettingsThatCannotBeUsed_AreRefused()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);
		using X509Certificate2 keyless = X509CertificateLoader.LoadCertificate(certificate.Export(X509ContentType.Cert));

		Assert.Throws<ArgumentException>(() => new SshTlsCarrierLayer(null!));
		Assert.Throws<ArgumentException>(() => new SshTlsCarrierLayer(new SshTlsServerOptions { Certificate = keyless }));
		Assert.Throws<ArgumentException>(
			() => new SshTlsCarrierLayer(new SshTlsServerOptions { Certificate = certificate, HandshakeTimeout = TimeSpan.Zero }));
		Assert.Throws<ArgumentException>(() => new SshTlsCarrierConnector(new SshTlsClientOptions { HandshakeTimeout = TimeSpan.Zero }));
		Assert.ThrowsAny<ArgumentException>(() => new SshTlsCarrierConnector(new SshTlsClientOptions { TimeProvider = null! }));
	}

	public void Dispose()
	{
		_authority.Dispose();
		_timeout.Dispose();
	}

	private SshTlsClientOptions Options()
	{
		// The test root publishes no revocation list.
		SshTlsClientOptions options = new() { RevocationMode = X509RevocationMode.NoCheck };
		options.TrustedRoots.Add(_authority);

		return options;
	}

	private SshTlsServerOptions RequiringClientCertificate(X509Certificate2 certificate)
	{
		SshTlsServerOptions options = new()
		{
			Certificate = certificate,
			RequireClientCertificate = true,
			RevocationMode = X509RevocationMode.NoCheck,
		};
		options.ClientTrustedRoots.Add(_authority);

		return options;
	}

	private async Task<(ISshCarrier Client, TappedCarrier Wire, Task<ISshCarrier> Serve)> StartAsync(
		X509Certificate2 certificate,
		SshTlsClientOptions options,
		EndPoint? target = null,
		SshTlsServerOptions? server = null)
	{
		InMemoryCarrierConnector network = new();
		SshTlsCarrierConnector connector = new(options, network);
		SshTlsCarrierLayer layer = new(server ?? new SshTlsServerOptions { Certificate = certificate });
		Task<ISshCarrier> connect = connector.ConnectAsync(target ?? Server, Token).AsTask();
		TappedCarrier wire = new(await network.AcceptAsync(Token));
		Task<ISshCarrier> serve = layer.AcceptAsync(wire, Token).AsTask();

		return (await connect, wire, serve);
	}

	// Both ends finish the handshake, and a byte crosses each way.
	private async Task AssertAcceptedAsync(
		X509Certificate2 certificate,
		SshTlsClientOptions options,
		EndPoint target,
		SshTlsServerOptions? server = null)
	{
		(ISshCarrier client, _, Task<ISshCarrier> serve) = await StartAsync(certificate, options, target, server);
		await using ISshCarrier near = client;
		await using ISshCarrier accepted = await serve;
		byte[] received = new byte[1];

		await near.Stream.WriteAsync(new byte[] { 7 }, Token);
		await accepted.Stream.ReadExactlyAsync(received, Token);
		await accepted.Stream.WriteAsync(received, Token);
		await near.Stream.ReadExactlyAsync(received, Token);

		Assert.Equal(7, received[0]);
	}

	private async Task AssertRefusedAsync(X509Certificate2 certificate, SshTlsClientOptions options, EndPoint? target = null)
	{
		InMemoryCarrierConnector network = new();
		SshTlsCarrierConnector connector = new(options, network);
		SshTlsCarrierLayer layer = new(new SshTlsServerOptions { Certificate = certificate });
		Task<ISshCarrier> connect = connector.ConnectAsync(target ?? Server, Token).AsTask();
		TappedCarrier wire = new(await network.AcceptAsync(Token));
		Task<ISshCarrier> serve = layer.AcceptAsync(wire, Token).AsTask();

		SshCarrierException failed = await Assert.ThrowsAsync<SshCarrierException>(() => connect);

		Assert.Equal(SshTlsCarrierConnector.LAYER_NAME, failed.Layer);
		Assert.IsType<AuthenticationException>(failed.InnerException);

		// In TLS 1.3 the server can be done before the client has judged its certificate.
		await AssertNothingArrivesAsync(serve);
		Assert.DoesNotContain(IDENTIFICATION, Encoding.Latin1.GetString(wire.CopySeen()), StringComparison.Ordinal);
	}

	// The end that does not judge fails its handshake, or gets a carrier on which not one byte ever arrives.
	private async Task AssertNothingArrivesAsync(Task<ISshCarrier> other)
	{
		try
		{
			await using ISshCarrier carrier = await other;
			Assert.Equal(0, await carrier.Stream.ReadAsync(new byte[1], Token));
		}
		catch (SshCarrierException refused)
		{
			Assert.Equal(SshTlsCarrierConnector.LAYER_NAME, refused.Layer);
		}
		catch (SshDisconnectedException lost)
		{
			Assert.Equal(SshDisconnectReason.ConnectionLost, lost.DisconnectReason);
		}
	}

	// What the other end sent before it closed is read to its end, which a carrier that was left open never reaches.
	private async Task AssertClosedAsync(InMemoryCarrier other)
	{
		byte[] buffer = new byte[4096];

		try
		{
			while (await other.Stream.ReadAsync(buffer, Token) > 0)
			{
			}
		}
		catch (SshDisconnectedException)
		{
			// Closing with data still unread breaks the pair, which is closed as well.
		}
	}

	private sealed class UnreachedConnector(Exception? failure = null) : ISshCarrierConnector
	{
		private int _calls;

		public int Calls => Volatile.Read(ref _calls);

		public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _calls);

			throw failure ?? new IOException("Nothing listens there.");
		}
	}

	private sealed class CountingVerifier(SshHostKeyDecision decision) : ISshHostKeyVerifier
	{
		private int _calls;

		public int Calls => Volatile.Read(ref _calls);

		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _calls);

			return ValueTask.FromResult(new SshHostKeyVerification { Decision = decision });
		}
	}
}
