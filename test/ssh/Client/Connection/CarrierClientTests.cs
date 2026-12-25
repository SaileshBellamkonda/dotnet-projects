// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>
/// A client on a carrier the server opened: the host key says which server it is, and only then is a credential chosen
/// (RFC 8071 section 3.1).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The handshake and the server own the carrier ends.")]
public sealed class CarrierClientTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ServiceProvider _provider;

	public CarrierClientTests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(20));
		ServiceCollection services = new();

		// A policy that accepts every unknown key, which this way of connecting must not ask.
		_ = services.AddSshClient().UseUnknownHostKeyPolicy(TestClient.OWNER, new AcceptingUnknownKeys());
		_provider = services.BuildServiceProvider();
	}

	private CancellationToken Token => _timeout.Token;

	private ISshCarrierClient Client => _provider.GetRequiredService<ISshCarrierClient>();

	[Fact]
	[Trait("Case", "TC-CALLHOME-009")]
	public async Task TheEntryThatTrustsTheKey_IsTheServer_AndItsCredentialIsTheOneUsed()
	{
		await using TestServer other = new();
		await using TestServer server = new();
		SshConnectionIdentity[] servers = [Registered(other, "device-1"), Registered(server, "device-2")];
		(InMemoryCarrier client, InMemoryCarrier called) = InMemoryCarrier.CreatePair();
		Task<SshConnection> serving = server.ServeAsync(called, TestServer.AnswerPassword, Token);

		await using ISshServerHandshake handshake = await Client.HandshakeAsync(client, servers, Token);

		Assert.Same(servers[1], handshake.Server);
		Assert.Empty(server.AuthenticationRequests);
		await using ISshConnection connection = await handshake.AuthenticateAsync(Token);
		await using SshConnection served = await serving;
		Assert.False(connection.IsServer);
		Assert.Equal(["none", "password"], server.AuthenticationRequests);
		await Assert.ThrowsAsync<InvalidOperationException>(() => handshake.AuthenticateAsync(Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-005")]
	public async Task UnknownKey_IsNeverAccepted_WhateverAPolicySays()
	{
		await using TestServer stranger = new();
		SshHostTrust trust = new() { Verifier = KnowingNothing(), UnknownKeys = new AcceptingUnknownKeys() };
		SshConnectionIdentity[] servers = [TestClient.Identity("device-1", trust: trust)];
		(InMemoryCarrier client, InMemoryCarrier called) = InMemoryCarrier.CreatePair();
		Task<SshConnection> serving = stranger.ServeAsync(called, TestServer.AnswerPassword, Token);

		SshHostKeyException failure = await Assert.ThrowsAsync<SshHostKeyException>(() => Client.HandshakeAsync(client, servers, Token).AsTask());

		Assert.Equal(SshHostKeyDecision.Unknown, failure.Decision);
		Assert.Empty(failure.HostName);
		Assert.Equal(SshFingerprint.Sha256(stranger.HostKey.Blob.Span), failure.Fingerprint);
		await Assert.ThrowsAnyAsync<SshException>(() => serving);
		Assert.Empty(stranger.AuthenticationRequests);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-006")]
	public async Task ChangedKeyOfOneEntry_IsReported_WhenNoEntryTrustsTheKey()
	{
		await using TestServer registered = new();
		await using TestServer caller = new();

		// The first entry has never heard of the key; the second one's store knows its name with another key.
		SshHostTrust changed = new() { Verifier = new SshKnownHostVerifier(new MemoryKnownHostStore(registered.Entry("device-2"))) };
		SshConnectionIdentity[] servers =
		[
			TestClient.Identity("device-1", trust: new SshHostTrust { Verifier = KnowingNothing() }),
			TestClient.Identity("device-2", trust: changed),
		];
		(InMemoryCarrier client, InMemoryCarrier called) = InMemoryCarrier.CreatePair();
		Task<SshConnection> serving = caller.ServeAsync(called, TestServer.AnswerPassword, Token);

		SshHostKeyChangedException failure = await Assert.ThrowsAsync<SshHostKeyChangedException>(() => Client.HandshakeAsync(client, servers, Token).AsTask());

		Assert.Equal("device-2", failure.HostName);
		Assert.Equal(SshFingerprint.Sha256(registered.HostKey.Blob.Span), failure.KnownFingerprint);
		await Assert.ThrowsAnyAsync<SshException>(() => serving);
		Assert.Empty(caller.AuthenticationRequests);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-CALLHOME-009")]
	public async Task EntryWithoutItsOwnTrustAndCredentials_IsRefused_AndTheCarrierClosed(bool withoutTrust)
	{
		await using TestServer server = new();
		SshConnectionIdentity entry = Registered(server, "device-1");
		entry = withoutTrust ? entry with { HostTrust = null } : entry with { Credentials = null };
		(InMemoryCarrier client, InMemoryCarrier called) = InMemoryCarrier.CreatePair();

		await Assert.ThrowsAsync<ArgumentException>(() => Client.HandshakeAsync(client, [entry], Token).AsTask());

		Assert.Equal(0, await called.Stream.ReadAsync(new byte[1], Token));
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-005")]
	public async Task DisposedHandshake_ClosesTheConnectionWithNothingAuthenticated()
	{
		await using TestServer server = new();
		(InMemoryCarrier client, InMemoryCarrier called) = InMemoryCarrier.CreatePair();
		Task<SshConnection> serving = server.ServeAsync(called, TestServer.AnswerPassword, Token);
		ISshServerHandshake handshake = await Client.HandshakeAsync(client, [Registered(server, "device-1")], Token);

		await handshake.DisposeAsync();

		await Assert.ThrowsAnyAsync<SshException>(() => serving);
		Assert.Empty(server.AuthenticationRequests);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => handshake.AuthenticateAsync(Token).AsTask());
	}

	// Such a key exchange has not shown, when the credential is chosen, that the other end holds the key.
	[Fact]
	[Trait("Case", "TC-CALLHOME-005")]
	public async Task KeyTheServerDidNotSignWith_FindsNoServer()
	{
		static void Unsigned(ISshAlgorithmsBuilder algorithms) => algorithms
			.AddKeyExchange(TestClient.OWNER, new UnsignedProofKeyExchange())
			.UpdateAlgorithmOrder(
				TestClient.OWNER,
				SshAlgorithmCategory.KeyExchange,
				static names => [.. names.OrderByDescending(static name => name == UnsignedProofKeyExchange.NAME)]);
		ServiceCollection services = new();
		_ = services.AddSshClient().ConfigureAlgorithms(Unsigned);
		await using ServiceProvider provider = services.BuildServiceProvider();
		await using TestServer server = new(Unsigned);
		(InMemoryCarrier client, InMemoryCarrier called) = InMemoryCarrier.CreatePair();
		Task<SshConnection> serving = server.ServeAsync(called, TestServer.AnswerPassword, Token);

		SshHostKeyException failure = await Assert.ThrowsAsync<SshHostKeyException>(() =>
			provider.GetRequiredService<ISshCarrierClient>().HandshakeAsync(client, [Registered(server, "device-1")], Token).AsTask());

		Assert.Equal(SshHostKeyDecision.Rejected, failure.Decision);
		await Assert.ThrowsAnyAsync<SshException>(() => serving);
		Assert.Empty(server.AuthenticationRequests);
	}

	public void Dispose()
	{
		_provider.Dispose();
		_timeout.Dispose();
	}

	private static SshKnownHostVerifier KnowingNothing() => new(new MemoryKnownHostStore());

	private static SshConnectionIdentity Registered(TestServer server, string name) =>
		TestClient.Identity(name, trust: new SshHostTrust { Verifier = new SshKnownHostVerifier(new MemoryKnownHostStore(server.Entry(name))) });
}
