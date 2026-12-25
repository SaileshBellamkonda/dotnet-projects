// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>Judging the server's host key before anything about the user is sent (RFC 4251 sections 4.1 and 9.3.4).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostKeyCheckTests : IDisposable
{
	private const string OTHER_HOST = "other.example";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public HostKeyCheckTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-TRUST-001")]
	public async Task KnownKey_IsAccepted(bool trustOfTheConnection)
	{
		await using TestServer server = new();
		await using TestClient client = trustOfTheConnection ? new TestClient(server.Connector) : TestClient.Knowing(server.Connector, server.Entry());
		SshHostTrust? trust = trustOfTheConnection ? new SshHostTrust { Verifier = new SshKnownHostVerifier(new MemoryKnownHostStore(server.Entry())) } : null;

		await AssertAcceptedAsync(server, client, RequiringServerAuthentication(trust));
	}

	[Fact]
	[Trait("Case", "TC-TRUST-002")]
	public async Task KeyNotInTheStore_IsRefused_WithItsTypeAndFingerprint()
	{
		await using TestServer server = new();
		await using TestClient client = TestClient.Knowing(server.Connector);

		SshHostKeyException failure = await AssertRefusedAsync<SshHostKeyException>(server, client, TestClient.Identity());

		Assert.Equal(SshHostKeyDecision.Unknown, failure.Decision);
		Assert.Equal(server.HostKey.KeyType, failure.KeyType);
		Assert.Equal(SshFingerprint.Sha256(server.HostKey.Blob.Span), failure.Fingerprint);
	}

	[Fact]
	[Trait("Case", "TC-CONNECT-002")]
	public async Task UnknownKey_IsRefusedByDefault_BeforeAnyCredential()
	{
		await using TestServer server = new();
		await using TestClient client = new(server.Connector);

		SshHostKeyException failure = await AssertRefusedAsync<SshHostKeyException>(server, client, TestClient.Identity());

		Assert.Equal(SshHostKeyDecision.Unknown, failure.Decision);
	}

	[Fact]
	[Trait("Case", "TC-CONNECT-003")]
	public async Task ChangedKey_FailsApart_BeforeAnyCredential()
	{
		await using TestServer server = new();
		await using TestClient client = TestClient.Knowing(server.Connector, server.Entry(key: server.OtherKey()));

		SshHostKeyChangedException failure = await AssertRefusedAsync<SshHostKeyChangedException>(server, client, TestClient.Identity());

		Assert.Equal(SshHostKeyDecision.Changed, failure.Decision);
	}

	[Fact]
	[Trait("Case", "TC-TRUST-003")]
	public async Task Policy_AcceptsAnUnknownKey_ButNeverAChangedOne()
	{
		AcceptingUnknownKeys policy = new();
		await using TestServer server = new();
		SshKnownHost differing = server.Entry(OTHER_HOST, key: server.OtherKey());
		await using TestClient client = new(server.Connector, builder => builder
			.UseUnknownHostKeyPolicy(TestClient.OWNER, policy)
			.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(TestClient.OWNER, new MemoryKnownHostStore(differing))));

		await AssertAcceptedAsync(server, client, RequiringServerAuthentication());
		await AssertRefusedAsync<SshHostKeyChangedException>(server, client, TestClient.Identity(OTHER_HOST));

		Assert.Equal(1, policy.Calls);
	}

	[Fact]
	[Trait("Case", "TC-TRUST-004")]
	public async Task ChangedKey_NamesHostFingerprintsAndTheStoredEntry()
	{
		await using TestServer server = new();
		SshPublicKey stored = server.OtherKey();
		await using TestClient client = TestClient.Knowing(server.Connector, server.Entry(key: stored));

		SshHostKeyChangedException failure = await AssertRefusedAsync<SshHostKeyChangedException>(server, client, TestClient.Identity());

		Assert.Equal(TestServer.HOST, failure.HostName);
		Assert.Equal(22, failure.Port);
		Assert.Equal(SshFingerprint.Sha256(server.HostKey.Blob.Span), failure.Fingerprint);
		Assert.Equal(SshFingerprint.Sha256(stored.Blob.Span), failure.KnownFingerprint);
		Assert.Equal(TestServer.ENTRY_SOURCE, failure.KnownKeySource);
	}

	[Theory]
	[InlineData(TestServer.HOST, 2222)]
	[InlineData(OTHER_HOST, 22)]
	[Trait("Case", "TC-TRUST-005")]
	public async Task TrustIsPerHostAndPort(string hostName, int port)
	{
		await using TestServer server = new();
		await using TestClient client = TestClient.Knowing(server.Connector, server.Entry());

		SshHostKeyException failure = await AssertRefusedAsync<SshHostKeyException>(server, client, TestClient.Identity(hostName, port));

		Assert.Equal(SshHostKeyDecision.Unknown, failure.Decision);
	}

	[Fact]
	[Trait("Case", "TC-TRUST-006")]
	public async Task Revocation_WinsOverTrust()
	{
		await using TestServer server = new();
		await using TestClient client = TestClient.Knowing(server.Connector, server.Entry(), server.Entry(kind: SshKnownHostKind.Revoked));

		SshHostKeyException failure = await AssertRefusedAsync<SshHostKeyException>(server, client, TestClient.Identity());

		Assert.Equal(SshHostKeyDecision.Revoked, failure.Decision);
	}

	[Fact]
	[Trait("Case", "TC-HOSTKEY-016")]
	public async Task ReExchange_NeverPutsAKeyToThePolicy()
	{
		AcceptingUnknownKeys policy = new();
		await using TestServer server = new();
		SshHostKeyCheck check = new(new SshKnownHostVerifier(new MemoryKnownHostStore()), policy);

		SshHostKeyVerification first = await check.VerifyAsync(Exchange(server.HostKey, again: false), Token);
		SshHostKeyVerification same = await check.VerifyAsync(Exchange(server.HostKey, again: true), Token);
		SshHostKeyVerification other = await check.VerifyAsync(Exchange(server.OtherKey(), again: true), Token);

		Assert.Equal(SshHostKeyDecision.Trusted, first.Decision);
		Assert.Equal(SshHostKeyDecision.Trusted, same.Decision);
		Assert.NotEqual(SshHostKeyDecision.Trusted, other.Decision);
		Assert.True(check.Refused);
		Assert.Equal(1, policy.Calls);
	}

	[Fact]
	[Trait("Case", "TC-HOSTKEY-016")]
	public async Task KeyThatIsRefusedAtAReExchange_EndsTheConnection()
	{
		await using TestServer server = new();
		ChangingItsMind verifier = new();
		await using TestClient client = new(server.Connector);
		Task<SshConnection> accepted = server.AcceptAsync(Token);
		await using ISshConnection connection = await client.ConnectAsync(TestClient.Identity(trust: new SshHostTrust { Verifier = verifier }), Token);
		await accepted;

		await Assert.ThrowsAsync<SshDisconnectedException>(async () =>
		{
			await connection.RequestKeyExchangeAsync(Token);
			await connection.SendGlobalRequestAsync(new SshRequest("probe@contoso.example", default, WantReply: true), Token);
		});

		await connection.Closed.WaitAsync(Token);
		Assert.True(verifier.AskedAgain);
	}

	[Fact]
	[Trait("Case", "TC-TRUST-002")]
	public async Task RestrictionThatTakesNoUnknownKey_KeepsThePolicyOut()
	{
		AcceptingUnknownKeys policy = new();
		await using TestServer server = new();
		await using TestClient client = new(server.Connector, builder => builder
			.UseUnknownHostKeyPolicy(TestClient.OWNER, policy)
			.ConfigureAlgorithms(static algorithms => algorithms.AddRestriction(TestClient.OWNER, new NoUnknownKeys())));

		await AssertRefusedAsync<SshHostKeyException>(server, client, TestClient.Identity());

		Assert.Equal(0, policy.Calls);
	}

	public void Dispose() => _timeout.Dispose();

	private static SshHostKeyContext Exchange(SshPublicKey key, bool again) => new()
	{
		HostName = TestServer.HOST,
		Port = 22,
		HostKey = key,
		Algorithm = key.KeyType,
		IsReExchange = again,
	};

	private sealed class ChangingItsMind : ISshHostKeyVerifier
	{
		public bool AskedAgain { get; private set; }

		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
		{
			AskedAgain |= context.IsReExchange;

			return ValueTask.FromResult(new SshHostKeyVerification
			{
				Decision = context.IsReExchange ? SshHostKeyDecision.Changed : SshHostKeyDecision.Trusted,
			});
		}
	}

	private sealed class NoUnknownKeys : ISshRestriction
	{
		public string Name => "no-unknown-keys";

		public bool AllowsUnknownHostKeys => false;
	}

	/// <summary>An identity whose method the libraries run only when they count the server as authenticated.</summary>
	private static SshConnectionIdentity RequiringServerAuthentication(SshHostTrust? trust = null) => TestClient.Identity(
		trust: trust,
		method: new PasswordMethod(
			TestServer.PASSWORD,
			SshTransportProtections.Confidentiality | SshTransportProtections.Integrity | SshTransportProtections.ServerAuthentication));

	private async Task AssertAcceptedAsync(TestServer server, TestClient client, SshConnectionIdentity identity)
	{
		Task<SshConnection> accepted = server.AcceptAsync(Token);
		await using ISshConnection connection = await client.ConnectAsync(identity, Token);
		await accepted;
		server.AuthenticationRequests.Clear();
	}

	/// <summary>The connect fails, the server is told why and no authentication request reaches it.</summary>
	private async Task<TException> AssertRefusedAsync<TException>(TestServer server, TestClient client, SshConnectionIdentity identity)
		where TException : SshHostKeyException
	{
		Task<SshConnection> accepted = server.AcceptAsync(Token);

		TException failure = await Assert.ThrowsAsync<TException>(() => client.ConnectAsync(identity, Token));
		SshDisconnectedException end = await Assert.ThrowsAsync<SshDisconnectedException>(() => accepted);

		Assert.Equal(SshDisconnectReason.HostKeyNotVerifiable, end.Disconnect?.Reason);
		Assert.Empty(server.AuthenticationRequests);

		return failure;
	}
}
