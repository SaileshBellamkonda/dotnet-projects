// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Security.Cryptography;

using GoldBull.Ssh.PublicKeys.Doubles;

namespace GoldBull.Ssh.PublicKeys;

public sealed partial class PublicKeySubsystemTests
{
	[Fact]
	[Trait("Case", "TC-PKSUB-009")]
	public async Task OnlyTheUsersOwnKeys_AreSeenAndRemoved()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SshPublicKey mine = TestKeys.Make();
		SshPublicKey theirs = TestKeys.Make();
		host.Keys.Seed("alice", mine);
		host.Keys.Seed("bob", theirs);
		SshPublicKeyClient client = await host.OpenClientAsync(Token);

		IReadOnlyList<SshAuthorizedKey> listed = await client.ListAsync(cancellationToken: Token);

		Assert.Equal(mine.Blob.ToArray(), Assert.Single(listed).Key.Blob.ToArray());
		await AssertStatusAsync(SshPublicKeyStatus.KeyNotFound, client.RemoveAsync(theirs, cancellationToken: Token));
		Assert.Single(host.Keys.Of("bob"));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-010")]
	public async Task RestrictedKey_IsRefusedTheSubsystem()
	{
		using SshEcdsaPrivateKey key = LoginKey();
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		host.Keys.Seed("alice", key.PublicKey, owner: "admin", new SshAuthorizedKeyOption("command-override", "backup", true));
		ISshConnection connection = await host.ConnectAsync(Token, method: new SshPublicKeyAuthenticationMethod(key));
		(int reads, int writes) = (host.Keys.Reads, host.Keys.Writes);

		Assert.False(await RequestsAsync(connection, SshSessionRequests.Subsystem(SshPublicKeySubsystemNames.PUBLICKEY)));

		Assert.Equal((reads, writes), (host.Keys.Reads, host.Keys.Writes));
	}

	// A key added through the subsystem has no expiry, so it would outlive the login that added it.
	[Fact]
	[Trait("Case", "TC-PKACCOUNTS-013")]
	public async Task TimeLimitedKey_IsRefusedTheSubsystem()
	{
		using SshEcdsaPrivateKey key = LoginKey();
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		await host.Keys.AddAsync("alice", new SshAuthorizedKey { Key = key.PublicKey, Expires = DateTimeOffset.UtcNow.AddDays(1) }, Token);
		ISshConnection connection = await host.ConnectAsync(Token, method: new SshPublicKeyAuthenticationMethod(key));
		(int reads, int writes) = (host.Keys.Reads, host.Keys.Writes);

		Assert.False(await RequestsAsync(connection, SshSessionRequests.Subsystem(SshPublicKeySubsystemNames.PUBLICKEY)));
		Assert.False(await RequestsAsync(connection, SshSessionRequests.Subsystem(SshPublicKeySubsystemNames.PUBLICKEY_P6R)));

		Assert.Equal((reads, writes), (host.Keys.Reads, host.Keys.Writes));
	}

	[Theory]
	[InlineData("alice", false)]
	[InlineData("bob", true)]
	[Trait("Case", "TC-PKSUB-011")]
	public async Task PolicyThatDeniesTheSubsystem_RefusesIt(string userName, bool allowed)
	{
		PublicKeyHostSettings settings = new() { Server = (server, _) => server.AddAuthorizationPolicy(PublicKeyHost.OWNER, "deny", new DenySubsystem("alice")) };
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, settings);
		ISshConnection connection = await host.ConnectAsync(Token, userName);

		Assert.Equal(allowed, await RequestsAsync(connection, SshSessionRequests.Subsystem(SshPublicKeySubsystemNames.PUBLICKEY)));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-012")]
	public async Task UnimplementedCriticalAttribute_FailsTheAdd()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SshPublicKeyClient client = await host.OpenClientAsync(Token);
		SshPublicKey key = TestKeys.Make();

		await AssertStatusAsync(
			SshPublicKeyStatus.AttributeNotSupported,
			client.AddAsync(new SshAuthorizedKey { Key = key, Options = [new("x11", string.Empty, true)] }, cancellationToken: Token));
		Assert.Empty(host.Keys.Of("alice"));
		await client.AddAsync(new SshAuthorizedKey { Key = key, Options = [new("x11", string.Empty, false)] }, cancellationToken: Token);

		Assert.Single(host.Keys.Of("alice"));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-013")]
	public async Task ExistingKey_IsReplacedOnlyWithOverwrite()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SshPublicKey key = TestKeys.Make();
		host.Keys.Seed("alice", key, owner: null, new SshAuthorizedKeyOption("comment", "old", false));
		SshPublicKeyClient client = await host.OpenClientAsync(Token);
		SshAuthorizedKey changed = new() { Key = key, Options = [new("comment", "new", false)] };

		await AssertStatusAsync(SshPublicKeyStatus.KeyAlreadyPresent, client.AddAsync(changed, cancellationToken: Token));
		Assert.Equal("old", CommentOf(host, "alice"));
		await client.AddAsync(changed, overwrite: true, Token);

		Assert.Equal("new", CommentOf(host, "alice"));
	}

	[Theory]
	[InlineData("192.0.2.10", true)]
	[InlineData("192.0.2.11", false)]
	[Trait("Case", "TC-PKSUB-014")]
	public async Task FromList_LimitsWhereTheKeyLogsInFrom(string address, bool accepted)
	{
		using SshEcdsaPrivateKey key = LoginKey();
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SshPublicKeyClient client = await host.OpenClientAsync(Token);
		await client.AddAsync(new SshAuthorizedKey { Key = key.PublicKey, Options = [new("from", "192.0.2.10", true)] }, cancellationToken: Token);
		Task<ISshConnection> connecting = host.ConnectAsync(Token, method: new SshPublicKeyAuthenticationMethod(key), address: address);

		if (accepted)
		{
			await connecting;
		}
		else
		{
			await Assert.ThrowsAsync<SshAuthenticationException>(() => connecting);
		}
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-015")]
	public async Task RestrictionOfAnAdministrator_CannotBeOverwritten()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SshPublicKey key = TestKeys.Make();
		SshAuthorizedKeyOption restriction = new("command-override", "backup", true);
		host.Keys.Seed("alice", key, owner: "admin", restriction);
		SshPublicKeyClient client = await host.OpenClientAsync(Token);

		await AssertStatusAsync(SshPublicKeyStatus.AccessDenied, client.AddAsync(new SshAuthorizedKey { Key = key }, overwrite: true, Token));

		Assert.Equal([restriction], Assert.Single(host.Keys.Of("alice")).Options);
		await AssertStatusAsync(SshPublicKeyStatus.AccessDenied, client.RemoveAsync(key, cancellationToken: Token));
		Assert.Single(host.Keys.Of("alice"));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-PKSUB-016")]
	public async Task FirstKey_CanTurnPasswordAuthenticationOff(bool setting)
	{
		PublicKeyHostSettings settings = new()
		{
			Server = (server, keys) =>
			{
				if (setting)
				{
					server.UseAuthenticationPolicy(PublicKeyHost.OWNER, new SshKeyOnlyAuthenticationPolicy(keys));
				}
			},
		};
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, settings);
		SshPublicKeyClient client = await host.OpenClientAsync(Token);
		await client.AddAsync(new SshAuthorizedKey { Key = TestKeys.Make() }, cancellationToken: Token);
		Task<ISshConnection> connecting = host.ConnectAsync(Token);

		if (setting)
		{
			SshAuthenticationException refusal = await Assert.ThrowsAsync<SshAuthenticationException>(() => connecting);
			Assert.Contains("publickey", refusal.RemainingMethods);
			Assert.DoesNotContain("password", refusal.RemainingMethods);
		}
		else
		{
			await connecting;
		}
	}

	[Theory]
	[InlineData(null)]
	[InlineData("command-override")]
	[InlineData("subsystem")]
	[InlineData("port-forward")]
	[InlineData("reverse-forward")]
	[Trait("Case", "TC-PKSUB-017")]
	public async Task EmptyRestriction_RefusesEverythingOfItsKind(string? attribute)
	{
		using SshEcdsaPrivateKey key = LoginKey();
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SshAuthorizedKeyOption[] options = attribute is null ? [] : [new(attribute, string.Empty, true)];
		host.Keys.Seed("alice", key.PublicKey, owner: null, options);
		ISshConnection connection = await host.ConnectAsync(Token, method: new SshPublicKeyAuthenticationMethod(key));
		using TcpListener target = new(IPAddress.Loopback, 0);
		target.Start();

		bool exec = await RequestsAsync(connection, SshSessionRequests.Command("true"));
		bool shell = await RequestsAsync(connection, SshSessionRequests.Shell());
		bool subsystem = await RequestsAsync(connection, SshSessionRequests.Subsystem(PublicKeyHost.ECHO));
		bool direct = await OpensAsync(connection, new SshForwardingEndpoint("127.0.0.1", ((IPEndPoint)target.LocalEndpoint).Port));
		SshRequestReply reverse = await connection.SendGlobalRequestAsync(
			new SshRequest("tcpip-forward", new PeerDataWriter().WriteString("127.0.0.1").WriteUInt32(0).ToArray(), true),
			Token);

		Assert.Equal(attribute != "command-override", exec);
		Assert.Equal(attribute != "command-override", shell);
		// A forced command with no subsystem list of its own leaves no subsystem either.
		Assert.Equal(attribute is not ("subsystem" or "command-override"), subsystem);
		Assert.Equal(attribute != "port-forward", direct);
		Assert.Equal(attribute != "reverse-forward", reverse.Succeeded);
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-018")]
	public async Task Version3_ListsTheNamespaceAndAttributes()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SshPublicKeyClient client = await host.OpenClientAsync(Token, version: 3);

		await client.AddAsync(new SshAuthorizedKey { Key = TestKeys.Make(), Options = [new("comment", "laptop", false)] }, cancellationToken: Token);
		SshAuthorizedKey entry = Assert.Single(await client.ListAsync(cancellationToken: Token));

		Assert.Equal(3, client.Version);
		Assert.Equal("laptop", Assert.Single(entry.Options, option => option.Name == "comment").Value);
		Assert.Equal(SshPublicKeySubsystemNames.DEFAULT_NAMESPACE, Assert.Single(entry.Options, option => option.Name == "namespace").Value);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key that signs owns the key it is given.")]
	private static SshEcdsaPrivateKey LoginKey() => new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

	private static string CommentOf(PublicKeyHost host, string userName) =>
		Assert.Single(Assert.Single(host.Keys.Of(userName)).Options, option => option.Name == "comment").Value;

	/// <summary>Sends a request on a session of its own and returns the answer.</summary>
	private async Task<bool> RequestsAsync(ISshConnection connection, SshRequest request)
	{
		await using ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);

		return await channel.SendRequestAsync(request, Token);
	}

	private async Task<bool> OpensAsync(ISshConnection connection, SshForwardingEndpoint target)
	{
		Task<ISshForwardedConnection> opening = connection.OpenTcpConnectionAsync(target, new SshForwardingEndpoint("127.0.0.1", 40000), Token).AsTask();
		await ((Task)opening).ContinueWith(static _ => { }, TaskScheduler.Default);

		if (opening.IsCompletedSuccessfully)
		{
			await using ISshForwardedConnection forwarded = await opening;

			return true;
		}

		await Assert.ThrowsAsync<SshChannelOpenException>(() => opening);

		return false;
	}

	private sealed class DenySubsystem(string userName) : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(request.User.UserName == userName && request.RequestName == "subsystem"
				? SshAuthorizationDecision.Deny
				: SshAuthorizationDecision.Abstain);
	}
}
