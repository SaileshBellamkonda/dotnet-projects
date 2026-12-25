// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuthenticationLimitTests : IDisposable
{
	private const string USER = AuthServer.USER;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AuthenticationLimitTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-AUTHPK-026")]
	public async Task SilentClient_IsDisconnectedAtTheAuthenticationTimeout()
	{
		ManualTimeProvider time = new();
		await using ServerHost host = await AuthServer.StartAsync(Token, static builder => builder.WithKeys(new MemoryKeyStore()), time);
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		Task<SshDisconnectedException> ended = Replies.DisconnectedAsync(peer, Token);
		time.Advance(TimeSpan.FromMinutes(1));
		await Task.Delay(100, Token);
		Assert.False(ended.IsCompleted);

		await Waiting.AdvanceUntilAsync(time, ended, TimeSpan.FromSeconds(61), Token);
		Assert.Equal(SshDisconnectReason.ByApplication, (await ended).Disconnect?.Reason);
		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-027")]
	public async Task FailedAttempts_AtTheLimit_Disconnect()
	{
		using TestKey unknown = TestKey.Ecdsa();
		MemoryKeyStore keys = new();
		await using ServerHost host = await AuthServer.StartAsync(Token, builder => builder
			.WithKeys(keys)
			.WithLimits(static limits => limits.MaximumAuthenticationAttempts = 3));
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		int answered = await Replies.UntilDisconnectedAsync(4, _ => peer.PublicKeyAsync(USER, unknown, Token), SshMessageNumbers.USERAUTH_FAILURE);

		Assert.Equal(3, answered);
		Assert.Equal(3, keys.Lookups.Count);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-AUTHPK-028")]
	public async Task Queries_PastTheLimit_Disconnect(bool authorized)
	{
		TestKey[] keys = [.. Enumerable.Range(0, 21).Select(static _ => TestKey.Ecdsa())];
		MemoryKeyStore store = new();

		if (authorized)
		{
			store.With(USER, keys);
		}

		// A refused query is a failed attempt too; that limit is raised there, so that the query limit is what counts.
		await using ServerHost host = await AuthServer.StartAsync(Token, builder => builder
			.WithKeys(store)
			.WithLimits(limits => limits.MaximumAuthenticationAttempts = authorized ? 20 : 40));
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		int answered = await Replies.UntilDisconnectedAsync(
			keys.Length,
			i => peer.AuthenticateAsync(USER, "publickey", Requests.Query(keys[i]), Token),
			authorized ? Replies.PUBLIC_KEY_OK : SshMessageNumbers.USERAUTH_FAILURE);

		Assert.Equal(20, answered);
		Assert.Equal(20, store.Lookups.Count);

		foreach (TestKey key in keys)
		{
			key.Dispose();
		}
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-004")]
	public async Task WrongPasswords_CountTowardTheLimit()
	{
		PasswordStore store = new PasswordStore().With(USER, "correct-horse");
		await using ServerHost host = await AuthServer.StartAsync(Token, builder => builder
			.WithPasswords(store)
			.WithLimits(static limits => limits.MaximumAuthenticationAttempts = 3));
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		int answered = await Replies.UntilDisconnectedAsync(4, _ => peer.PasswordAsync(USER, "wrong", Token), SshMessageNumbers.USERAUTH_FAILURE);

		Assert.Equal(3, answered);
		Assert.Equal(3, store.Attempts.Count);
	}
}
