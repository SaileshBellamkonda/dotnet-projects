// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using GoldBull.Ssh.Carriers.Tls.Doubles;

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>
/// SSH inside TLS, over in-memory carriers.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The carrier on top owns the one under it.")]
[Trait("Category", "Pending")]
public sealed class TlsCarrierTests : IDisposable
{
	private const string IDENTIFICATION = "SSH-2.0-";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly X509Certificate2 _authority = TestCertificates.Authority();

	public TlsCarrierTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	private static DnsEndPoint Server => new(PeerSshServer.HOST, 22);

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

	private async Task<(ISshCarrier Client, TappedCarrier Wire, Task<ISshCarrier> Serve)> StartAsync(X509Certificate2 certificate, SshTlsClientOptions options)
	{
		InMemoryCarrierConnector network = new();
		SshTlsCarrierConnector connector = new(options, network);
		SshTlsCarrierLayer layer = new(new SshTlsServerOptions { Certificate = certificate });
		Task<ISshCarrier> connect = connector.ConnectAsync(Server, Token).AsTask();
		TappedCarrier wire = new(await network.AcceptAsync(Token));
		Task<ISshCarrier> serve = layer.AcceptAsync(wire, Token).AsTask();

		return (await connect, wire, serve);
	}

	private async Task AssertRefusedAsync(X509Certificate2 certificate, SshTlsClientOptions options)
	{
		InMemoryCarrierConnector network = new();
		SshTlsCarrierConnector connector = new(options, network);
		SshTlsCarrierLayer layer = new(new SshTlsServerOptions { Certificate = certificate });
		Task<ISshCarrier> connect = connector.ConnectAsync(Server, Token).AsTask();
		TappedCarrier wire = new(await network.AcceptAsync(Token));
		Task<ISshCarrier> serve = layer.AcceptAsync(wire, Token).AsTask();

		SshCarrierException failed = await Assert.ThrowsAsync<SshCarrierException>(() => connect);

		Assert.Equal(SshTlsCarrierConnector.LAYER_NAME, failed.Layer);
		Assert.IsType<AuthenticationException>(failed.InnerException);
		Assert.DoesNotContain(IDENTIFICATION, Encoding.Latin1.GetString(wire.CopySeen()), StringComparison.Ordinal);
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
