// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.PublicKeys.Doubles;

namespace GoldBull.Ssh.PublicKeys;

public sealed partial class PublicKeySubsystemTests
{
	// An expiry time an administrator set is a preset like any restriction.
	[Fact]
	[Trait("Case", "TC-PKSUB-029")]
	public async Task ExpiryTime_OfAnAdministrator_IsNotTheUsersToLift()
	{
		DateTimeOffset expires = new(2100, 1, 1, 0, 0, 0, TimeSpan.Zero);
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SshPublicKey theirs = TestKeys.Make();
		SshPublicKey mine = TestKeys.Make();
		await host.Keys.AddAsync("alice", new SshAuthorizedKey { Key = theirs, Owner = "admin", Expires = expires }, Token);
		await host.Keys.AddAsync("alice", new SshAuthorizedKey { Key = mine, Owner = "alice", Expires = expires }, Token);
		SshPublicKeyClient client = await host.OpenClientAsync(Token);

		await AssertStatusAsync(SshPublicKeyStatus.AccessDenied, client.AddAsync(new SshAuthorizedKey { Key = theirs }, overwrite: true, Token));
		await AssertStatusAsync(SshPublicKeyStatus.AccessDenied, client.RemoveAsync(theirs, cancellationToken: Token));
		await client.AddAsync(new SshAuthorizedKey { Key = mine }, overwrite: true, Token);

		Assert.All(host.Keys.Of("alice"), entry => Assert.Equal(expires, entry.Expires));
		Assert.Equal(2, host.Keys.Of("alice").Count);
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-030")]
	public async Task CompulsoryRefusal_ReplacesWhatTheClientSends()
	{
		PublicKeyHostSettings settings = new()
		{
			Subsystem = options =>
			{
				options.Attributes.Add(new("x11", true));
				options.Attributes.Add(new("port-forward", true));
			},
		};
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, settings);
		SshPublicKeyClient client = await host.OpenClientAsync(Token);

		await client.AddAsync(new SshAuthorizedKey { Key = TestKeys.Make(), Options = [new("port-forward", "db.example.test", false)] }, cancellationToken: Token);

		Assert.Equal(
			[new("x11", string.Empty, true), new("port-forward", string.Empty, true)],
			Assert.Single(host.Keys.Of("alice")).Options);
	}

	// The server has no value of its own for such an attribute.
	[Fact]
	[Trait("Case", "TC-PKSUB-030")]
	public async Task CompulsoryAttributeWithoutAValue_HasToBeSent()
	{
		PublicKeyHostSettings settings = new()
		{
			Subsystem = options => options.Attributes.Add(new("from", true)),
		};
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, settings);
		SshPublicKeyClient client = await host.OpenClientAsync(Token);
		SshPublicKey key = TestKeys.Make();

		await AssertStatusAsync(SshPublicKeyStatus.AccessDenied, client.AddAsync(new SshAuthorizedKey { Key = key }, cancellationToken: Token));
		Assert.Empty(host.Keys.Of("alice"));
		await client.AddAsync(new SshAuthorizedKey { Key = key, Options = [new("from", "192.0.2.10", true)] }, cancellationToken: Token);

		Assert.Single(host.Keys.Of("alice"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-PKSUB-031")]
	public async Task PolicyThatRefusesOrFails_Denies(bool fails)
	{
		PublicKeyHostSettings settings = new()
		{
			Subsystem = options =>
			{
				options.AccessPolicy = new RefusingPolicy(fails);
				options.CertificateFormats.Add(FORMAT);
			},
		};
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, settings);
		SshPublicKey key = TestKeys.Make();
		host.Keys.Seed("alice", key);
		SshPublicKeyClient client = await host.OpenClientAsync(Token, version: 3);

		await AssertStatusAsync(SshPublicKeyStatus.AccessDenied, client.RemoveAsync(key, cancellationToken: Token));
		await AssertStatusAsync(SshPublicKeyStatus.ActionNotAuthorized, client.AddCertificateAsync(Certificate(), cancellationToken: Token));

		Assert.Single(host.Keys.Of("alice"));
		Assert.Empty(host.Certificates.Of("alice"));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-032")]
	public async Task CertificateLimit_AndAttributeLimit_RefuseTheNext()
	{
		PublicKeyHostSettings settings = new()
		{
			Subsystem = options =>
			{
				options.AccessPolicy = new AccessPolicy();
				options.CertificateFormats.Add(FORMAT);
				options.MaximumCertificatesPerUser = 1;
				options.MaximumAttributesPerRequest = 2;
			},
		};
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, settings);
		SshPublicKeyClient client = await host.OpenClientAsync(Token, version: 3);
		await client.AddCertificateAsync(Certificate(), cancellationToken: Token);
		SshAuthorizedKeyOption[] three = [new("comment", "a", false), new("comment", "b", false), new("comment", "c", false)];

		await AssertStatusAsync(SshPublicKeyStatus.StorageExceeded, client.AddCertificateAsync(Certificate(2), cancellationToken: Token));
		await AssertStatusAsync(
			SshPublicKeyStatus.GeneralFailure,
			client.AddAsync(new SshAuthorizedKey { Key = TestKeys.Make(), Options = three }, cancellationToken: Token));

		Assert.Single(host.Certificates.Of("alice"));
		Assert.Empty(host.Keys.Of("alice"));
	}

	// Without a status the two sides are out of step, so the client is not used again.
	[Fact]
	[Trait("Case", "TC-PKSUB-033")]
	public async Task AnswerLongerThanTheClientAccepts_EndsTheClient()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		host.Keys.Seed("alice", TestKeys.Make());
		host.Keys.Seed("alice", TestKeys.Make());
		ISshConnection connection = await host.ConnectAsync(Token);
		await using SshPublicKeyClient client = await SshPublicKeyClient.OpenAsync(connection, new SshPublicKeyClientOptions { MaximumResponseLength = 200 }, Token);

		await Assert.ThrowsAsync<SshPublicKeySubsystemException>(() => client.ListAsync(cancellationToken: Token));
		await Assert.ThrowsAsync<SshPublicKeySubsystemException>(() => client.ListAttributesAsync(Token));
	}

	// The user sees the default namespace, those their certificates are in and those they may manage.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-PKSUB-034")]
	public async Task Namespaces_AreThoseTheUserMaySee(bool manage)
	{
		await using PublicKeyHost host = await CertificateHostAsync(new AccessPolicy(manage: manage));
		await host.Certificates.AddAsync("alice", Certificate(certificateNamespace: "mine"), Token);
		await host.Certificates.AddAsync("bob", Certificate(certificateNamespace: "theirs"), Token);
		SshPublicKeyClient client = await host.OpenClientAsync(Token, version: 3);

		IReadOnlyList<string> namespaces = await client.ListNamespacesAsync(Token);

		Assert.Equal(manage ? ["ssh", "mine", "theirs"] : ["ssh", "mine"], namespaces);
		Assert.Equal("mine", Assert.Single(await client.ListCertificatesAsync(Token)).Namespace);
	}

	// The key store holds the keys that log in, so a key for something else never gets there.
	[Fact]
	[Trait("Case", "TC-PKSUB-035")]
	public async Task KeyOfAnotherNamespace_IsNotStored()
	{
		await using PublicKeyHost host = await CertificateHostAsync(new AccessPolicy(create: true));
		await host.Certificates.AddAsync("alice", Certificate(certificateNamespace: "kmip"), Token);
		SshPublicKey key = TestKeys.Make();
		host.Keys.Seed("alice", key);
		SshPublicKeyClient client = await host.OpenClientAsync(Token, version: 3);
		SshAuthorizedKey Named(string certificateNamespace) =>
			new() { Key = TestKeys.Make(), Options = [new("namespace", certificateNamespace, true)] };

		await AssertStatusAsync(SshPublicKeyStatus.ActionNotAuthorized, client.AddAsync(Named("kmip"), cancellationToken: Token));
		await AssertStatusAsync(SshPublicKeyStatus.CannotCreateNamespace, client.AddAsync(Named("new"), cancellationToken: Token));
		await AssertStatusAsync(SshPublicKeyStatus.KeyNotFound, client.RemoveAsync(key, [new("namespace", "kmip", true)], Token));
		Assert.Empty(await client.ListAsync([new("namespace", "kmip", true)], Token));

		Assert.Single(host.Keys.Of("alice"));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-036")]
	public async Task KeyOnlyPolicy_PutsTheKeyInThePlaceOfThePassword()
	{
		MemoryKeyStore keys = new();
		keys.Seed("alice", TestKeys.Make());
		SshAuthenticationRequirement wrapped = new()
		{
			Sequences = [["password", "keyboard-interactive"], ["password"], ["publickey"], ["gssapi-with-mic"]],
			AllowsNone = true,
		};
		SshKeyOnlyAuthenticationPolicy policy = new(keys, new FixedPolicy(wrapped));

		SshAuthenticationRequirement requirement = await policy.GetRequirementAsync("alice", null, Token);

		Assert.Equal([["publickey", "keyboard-interactive"], ["publickey"], ["gssapi-with-mic"]], requirement.Sequences);
		Assert.False(requirement.AllowsNone);
		Assert.Same(wrapped, await policy.GetRequirementAsync("bob", null, Token));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-036")]
	public async Task KeyOnlyPolicy_KeepsAnAccountClosed()
	{
		MemoryKeyStore keys = new();
		keys.Seed("alice", TestKeys.Make());
		SshAuthenticationRequirement closed = new();

		Assert.Same(closed, await new SshKeyOnlyAuthenticationPolicy(keys, new FixedPolicy(closed)).GetRequirementAsync("alice", null, Token));
		Assert.Equal([["publickey"]], (await new SshKeyOnlyAuthenticationPolicy(keys).GetRequirementAsync("alice", null, Token)).Sequences);
	}

	private sealed class FixedPolicy(SshAuthenticationRequirement requirement) : ISshAuthenticationPolicy
	{
		public ValueTask<SshAuthenticationRequirement> GetRequirementAsync(string userName, EndPoint? remoteEndPoint, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(requirement);
	}

	private sealed class RefusingPolicy(bool fails) : ISshPublicKeyAccessPolicy
	{
		public ValueTask<bool> CanChangeKeyAsync(string userName, SshAuthorizedKey stored, CancellationToken cancellationToken = default) => Answer();

		public ValueTask<bool> CanManageCertificatesAsync(string userName, string certificateNamespace, CancellationToken cancellationToken = default) => Answer();

		public ValueTask<bool> CanCreateNamespaceAsync(string userName, string certificateNamespace, CancellationToken cancellationToken = default) => Answer();

		private ValueTask<bool> Answer() => fails ? throw new InvalidOperationException("No answer.") : ValueTask.FromResult(false);
	}
}
