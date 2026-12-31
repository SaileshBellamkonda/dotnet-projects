// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>Connecting a client, its failures and its time limits (RFC 4253, RFC 4252).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ConnectTests : IDisposable
{
	private const string CONSUMER_CIPHER = "rot@example.com";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ConnectTests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(20));
	}

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CONNECT-001")]
	public async Task KnownHostAndPassword_GiveAUsableConnection()
	{
		await using TestServer server = new();
		await using TestClient client = TestClient.Knowing(server.Connector, server.Entry());
		Task<SshConnection> accepted = server.AcceptAsync(Token);

		await using ISshConnection connection = await client.ConnectAsync(TestClient.Identity(), Token);
		await accepted;
		SshRequestReply reply = await connection.SendGlobalRequestAsync(new SshRequest("ping@goldbull.test", default, WantReply: true), Token);

		Assert.False(connection.IsServer);
		Assert.Equal(TestServer.USER, connection.UserName);
		Assert.False(reply.Succeeded);
		Assert.Single(server.AuthenticationRequests, static method => method == "password");
	}

	[Fact]
	[Trait("Case", "TC-CONNECT-007")]
	public async Task Connection_SaysWhatTheServerIdentifiedItselfWith()
	{
		await using TestServer server = new() { Identification = new SshIdentification("TestServer_1", "lab build") };
		await using TestClient client = TestClient.Knowing(server.Connector, server.Entry());
		Task<SshConnection> accepted = server.AcceptAsync(Token);

		await using ISshConnection connection = await client.ConnectAsync(TestClient.Identity(), Token);
		await accepted;

		ISshServerIdentificationSource source = Assert.IsType<ISshServerIdentificationSource>(connection, exactMatch: false);
		Assert.Equal("SSH-2.0-TestServer_1 lab build", source.ServerIdentification);
	}

	[Fact]
	[Trait("Case", "TC-CONNECT-004")]
	public async Task NoListener_FailsWithoutRetrying()
	{
		RefusingConnector connector = new();
		await using TestClient client = new(connector);
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
		limit.CancelAfter(TimeSpan.FromSeconds(5));

		await Assert.ThrowsAsync<SshCarrierException>(() => client.ConnectAsync(TestClient.Identity(), limit.Token));

		Assert.Equal(1, connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CONNECT-005")]
	public async Task CancelWhileOpeningTheCarrier_Ends()
	{
		SilentConnector connector = new();
		await using TestClient client = new(connector);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<ISshConnection> connect = client.ConnectAsync(TestClient.Identity(), cancel.Token);
		await connector.Started.WaitAsync(Token);

		await cancel.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connect);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CONNECT-005")]
	public async Task CancelDuringTheHandshake_ClosesTheCarrier(bool afterIdentification)
	{
		InMemoryCarrierConnector connector = new();
		await using TestClient client = new(connector);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<ISshConnection> connect = client.ConnectAsync(TestClient.Identity(), cancel.Token);
		await using ScriptedPeer peer = new(await connector.AcceptAsync(Token));
		await peer.ReadLineAsync(Token);

		if (afterIdentification)
		{
			await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
			await peer.ReadPacketAsync(Token);
		}

		await cancel.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connect);
		await peer.ReadToEndAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-CONNECT-005")]
	public async Task CancelDuringAuthentication_EndsTheConnection()
	{
		await using TestServer server = new();
		await using TestClient client = TestClient.Knowing(server.Connector, server.Entry());
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<ISshConnection> connect = client.ConnectAsync(TestClient.Identity(), cancel.Token);
		SshTransport transport = await server.AcceptTransportAsync(await server.Connector.AcceptAsync(Token), Token);
		await transport.AcceptServiceAsync(Token);
		await transport.ReceiveAsync(Token);

		await cancel.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connect);
		await transport.Closed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-CONNECT-006")]
	public async Task SilentServer_FailsAfterTheHandshakeTimeout()
	{
		ManualTimeProvider clock = new();
		InMemoryCarrierConnector connector = new();
		await using TestClient client = new(connector, register: services => services.AddSingleton<TimeProvider>(clock));
		Task<ISshConnection> connect = client.ConnectAsync(TestClient.Identity(), Token);
		await using ScriptedPeer peer = new(await connector.AcceptAsync(Token));
		await peer.ReadLineAsync(Token);

		clock.Advance(TimeSpan.FromSeconds(29));
		Assert.False(connect.IsCompleted);
		clock.Advance(TimeSpan.FromSeconds(1));

		await Assert.ThrowsAsync<SshDisconnectedException>(() => connect);
	}

	[Fact]
	[Trait("Case", "TC-LOGGING-001")]
	public async Task NoneMac_IsWarnedAbout()
	{
		PlainCipher cipher = new("none");
		NoneMac mac = new();
		void Prefer(ISshAlgorithmsBuilder algorithms) => algorithms
			.AddCipher(TestClient.OWNER, cipher)
			.AddMac(TestClient.OWNER, mac)
			.UpdateAlgorithmOrder(TestClient.OWNER, SshAlgorithmCategory.Cipher, static names => [.. names.OrderByDescending(static name => name == "none")])
			.UpdateAlgorithmOrder(TestClient.OWNER, SshAlgorithmCategory.Mac, static names => [.. names.OrderByDescending(static name => name == "none")]);
		using RecordingLoggerFactory log = new();
		await using TestServer server = new(Prefer);
		await using TestClient client = new(
			server.Connector,
			builder => builder.ConfigureAlgorithms(Prefer),
			services => services.AddSingleton<ILoggerFactory>(log));
		SshHostTrust trust = new() { Verifier = new SshKnownHostVerifier(new MemoryKnownHostStore(server.Entry())) };
		Task<SshConnection> accepted = server.AcceptAsync(Token);

		await using ISshConnection connection = await client.ConnectAsync(
			TestClient.Identity(trust: trust, method: new PasswordMethod(TestServer.PASSWORD, SshTransportProtections.None)),
			Token);
		await accepted;

		Assert.Equal("none", connection.Algorithms.MacClientToServer);
		Assert.Contains(log.Entries, static entry => entry.Level == LogLevel.Warning && entry.Message.Contains("No MAC", StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-026")]
	public async Task ConsumerCipher_IsNegotiatedAndUsed()
	{
		PlainCipher cipher = new(CONSUMER_CIPHER);
		void Prefer(ISshAlgorithmsBuilder algorithms) => algorithms
			.AddCipher(TestClient.OWNER, cipher)
			.UpdateAlgorithmOrder(TestClient.OWNER, SshAlgorithmCategory.Cipher, static names => [.. names.OrderByDescending(static name => name == CONSUMER_CIPHER)]);
		await using TestServer server = new(Prefer);
		await using TestClient client = new(server.Connector, builder => builder.ConfigureAlgorithms(Prefer));
		SshHostTrust trust = new() { Verifier = new SshKnownHostVerifier(new MemoryKnownHostStore(server.Entry())) };
		Task<SshConnection> accepted = server.AcceptAsync(Token);

		await using ISshConnection connection = await client.ConnectAsync(TestClient.Identity(trust: trust), Token);
		await accepted;

		Assert.Equal(CONSUMER_CIPHER, connection.Algorithms.CipherClientToServer);
		Assert.Equal(CONSUMER_CIPHER, connection.Algorithms.CipherServerToClient);
		Assert.NotEmpty(cipher.Created);
		Assert.All(cipher.Created, created => Assert.Equal((cipher.KeyLength, cipher.IvLength), created));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-027")]
	public async Task ConsumerCipherOnTheClientOnly_FailsNegotiation()
	{
		await using TestServer server = new();
		await using TestClient client = new(server.Connector, static builder => builder.ConfigureAlgorithms(static algorithms => algorithms
			.AddCipher(TestClient.OWNER, new PlainCipher(CONSUMER_CIPHER))
			.RemoveCipher(TestClient.OWNER, SshCipherNames.AES128_CTR)
			.RemoveCipher(TestClient.OWNER, SshCipherNames.AES192_CTR)
			.RemoveCipher(TestClient.OWNER, SshCipherNames.AES256_CTR)
			.RemoveCipher(TestClient.OWNER, SshCipherNames.AEAD_AES_128_GCM)
			.RemoveCipher(TestClient.OWNER, SshCipherNames.AEAD_AES_256_GCM)
			.RemoveCipher(TestClient.OWNER, "aes128-gcm@openssh.com")
			.RemoveCipher(TestClient.OWNER, "aes256-gcm@openssh.com")));
		Task<SshConnection> accepted = server.AcceptAsync(Token);

		await Assert.ThrowsAsync<SshNegotiationException>(() => client.ConnectAsync(TestClient.Identity(), Token));
		await Assert.ThrowsAnyAsync<SshDisconnectedException>(() => accepted);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-028")]
	public async Task RemovedCipher_IsNotNegotiated()
	{
		await using TestServer server = new(static algorithms => algorithms
			.RemoveCipher(TestClient.OWNER, SshCipherNames.AES128_CTR)
			.RemoveCipher(TestClient.OWNER, SshCipherNames.AES192_CTR)
			.RemoveCipher(TestClient.OWNER, SshCipherNames.AEAD_AES_128_GCM)
			.RemoveCipher(TestClient.OWNER, SshCipherNames.AEAD_AES_256_GCM)
			.RemoveCipher(TestClient.OWNER, "aes128-gcm@openssh.com")
			.RemoveCipher(TestClient.OWNER, "aes256-gcm@openssh.com"));
		await using TestClient client = new(server.Connector, static builder => builder.ConfigureAlgorithms(static algorithms => algorithms
			.RemoveCipher(TestClient.OWNER, SshCipherNames.AES256_CTR)));
		Task<SshConnection> accepted = server.AcceptAsync(Token);

		await Assert.ThrowsAsync<SshNegotiationException>(() => client.ConnectAsync(TestClient.Identity(), Token));
		await Assert.ThrowsAnyAsync<SshDisconnectedException>(() => accepted);
	}

	public void Dispose() => _timeout.Dispose();
}
