// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Ssh.Server.Policy.Doubles;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>What the restrictions, owners and ages of keys do.</summary>
public sealed partial class CommandPolicyTests
{
	// RFC 4819 section 4.1: the command of a key runs in place of the command or shell that was asked for, so both
	// requests succeed and neither starts what the client named.
	[Fact]
	[Trait("Case", "TC-POLICY-006")]
	public async Task ForcedCommandKey_RunsOnlyThatCommand()
	{
		using UserKey key = new();
		KeyStore store = new(new SshAuthorizedKey { Key = key.PublicKey, Options = [new SshAuthorizedKeyOption("command-override", "backup", IsCritical: true)] });
		await using PolicyServer server = await StartWithKeysAsync(store);
		await using PolicyPeer peer = await LoginWithKeyAsync(server, key);

		Assert.True((await peer.SessionAsync(SshSessionRequests.Command("rm -rf /"), Token)).Accepted);
		Assert.True((await peer.SessionAsync(SshSessionRequests.Shell(), Token)).Accepted);
		Assert.True((await peer.SessionAsync(SshSessionRequests.Command("backup"), Token)).Accepted);
		Assert.Equal(["backup", "backup", "backup"], server.Commands.Started);
	}

	[Theory]
	[InlineData("192.0.2.5", SshMessageNumbers.USERAUTH_SUCCESS)]
	[InlineData("198.51.100.5", SshMessageNumbers.USERAUTH_FAILURE)]
	[Trait("Case", "TC-POLICY-007")]
	public async Task SourceLimitedKey_WorksOnlyFromItsNetwork(string source, byte expected)
	{
		using UserKey key = new();
		KeyStore store = new(new SshAuthorizedKey { Key = key.PublicKey, Options = [new SshAuthorizedKeyOption("from", "192.0.2.0/24", IsCritical: true)] });
		await using PolicyServer server = await StartWithKeysAsync(store);
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(source), Token);

		Assert.Equal(expected, await peer.PublicKeyAsync(PolicyServer.USER, key, Token));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-008")]
	public async Task AdministratorWithRightCredentials_IsRefusedByDefault()
	{
		string administrator = OperatingSystem.IsWindows() ? "Administrator" : "root";
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(Token, static rules => rules.Sessions());
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token);

		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, await peer.PasswordAsync(administrator, PolicyServer.PASSWORD, Token));
		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, await peer.PasswordAsync(PolicyServer.USER, PolicyServer.PASSWORD, Token));
	}

	[Theory]
	[InlineData(-1, SshMessageNumbers.USERAUTH_SUCCESS)]
	[InlineData(1, SshMessageNumbers.USERAUTH_FAILURE)]
	[Trait("Case", "TC-POLICY-018")]
	public async Task ExpiringKey_StopsWorkingAtItsExpiry(int secondsAfterExpiry, byte expected)
	{
		ManualTimeProvider time = new();
		using UserKey key = new();
		DateTimeOffset expires = time.GetUtcNow() + TimeSpan.FromHours(1);
		KeyStore store = new(new SshAuthorizedKey { Key = key.PublicKey, Owner = PolicyServer.USER, Expires = expires });
		await using PolicyServer server = await StartWithKeysAsync(store, time);
		time.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(secondsAfterExpiry));
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token);

		Assert.Equal(expected, await peer.PublicKeyAsync(PolicyServer.USER, key, Token));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-019")]
	public async Task LastUse_IsRecordedForTheKeyThatLoggedInOnly()
	{
		using UserKey used = new();
		using UserKey queried = new();
		KeyUses uses = new();
		KeyStore store = new(new SshAuthorizedKey { Key = used.PublicKey }, new SshAuthorizedKey { Key = queried.PublicKey });
		await using PolicyServer server = await StartWithKeysAsync(store, configure: builder => builder.UseKeyUseRecorder(PolicyServer.OWNER, uses));
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token);

		Assert.Equal(SshMessageNumbers.AUTHENTICATION_METHOD_FIRST, await peer.QueryAsync(PolicyServer.USER, queried, Token));
		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, await peer.PublicKeyAsync(PolicyServer.USER, used, Token));
		await Waiting.UntilAsync(() => !uses.Recorded.IsEmpty, Token);
		(string user, SshPublicKey key) = Assert.Single(uses.Recorded);
		Assert.Equal(PolicyServer.USER, user);
		Assert.Equal(used.Blob, key.Blob.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-POLICY-019")]
	public async Task KeyUseThatCannotBeRecorded_DoesNotFailTheLogin()
	{
		using UserKey key = new();
		KeyStore store = new(new SshAuthorizedKey { Key = key.PublicKey });
		await using PolicyServer server = await StartWithKeysAsync(store, configure: static builder => builder.UseKeyUseRecorder(PolicyServer.OWNER, new FailingKeyUses()));
		await using PolicyPeer peer = await LoginWithKeyAsync(server, key);

		Assert.True((await peer.SessionAsync(SshSessionRequests.Command("date"), Token)).Accepted);
	}

	private Task<PolicyServer> StartWithKeysAsync(KeyStore store, TimeProvider? time = null, Action<ISshServerBuilder>? configure = null) =>
		PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions(),
			builder =>
			{
				builder.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(PolicyServer.OWNER, store));
				configure?.Invoke(builder);
			},
			time);

	private async Task<PolicyPeer> LoginWithKeyAsync(PolicyServer server, UserKey key)
	{
		PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token);
		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, await peer.PublicKeyAsync(PolicyServer.USER, key, Token));
		peer.StartConnection();

		return peer;
	}

	private sealed class FailingKeyUses : ISshKeyUseRecorder
	{
		public ValueTask RecordAsync(string userName, SshPublicKey key, DateTimeOffset time, CancellationToken cancellationToken = default) =>
			throw new InvalidOperationException("The double fails.");
	}

	private sealed class KeyUses : ISshKeyUseRecorder
	{
		public ConcurrentQueue<(string User, SshPublicKey Key)> Recorded { get; } = new();

		public ValueTask RecordAsync(string userName, SshPublicKey key, DateTimeOffset time, CancellationToken cancellationToken = default)
		{
			Recorded.Enqueue((userName, key));

			return ValueTask.CompletedTask;
		}
	}
}
