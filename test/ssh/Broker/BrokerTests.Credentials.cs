// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Broker.Doubles;
using GoldBull.Ssh.Client.Authentication;

namespace GoldBull.Ssh.Broker;

public sealed partial class BrokerTests
{
	[Theory]
	[InlineData("key")]
	[InlineData("password")]
	[InlineData("user")]
	[InlineData("expected host key")]
	[Trait("Case", "TC-BROKER-021")]
	public async Task OtherCredentials_AreGivenAConnectionOfTheirOwn(string change)
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		ISshConnection first = await ConnectAsync(server, Sharing);
		Assert.Equal("one\n", await RunAsync(first, "echo one"));

		switch (change)
		{
			case "key":
				_resolver.RotateKey();
				break;
			case "password":
				_resolver.PasswordVersion++;
				break;
			case "user":
				_resolver.Change = static (_, identity) => ValueTask.FromResult<SshConnectionIdentity?>(identity with { UserName = "bob" });
				break;
			default:
				_resolver.Change = (_, identity) => ValueTask.FromResult<SshConnectionIdentity?>(identity with { ExpectedHostKey = server.HostKey });
				break;
		}

		ISshConnection second = await ConnectAsync(server, Sharing);
		Assert.Equal(2, server.Authentications);
		ISshConnection third = await ConnectAsync(server, Sharing);
		Assert.Equal(2, server.Authentications);

		// Who has the old connection keeps it, and it ends when its last client leaves.
		Assert.Equal("two\n", await RunAsync(first, "echo two"));
		Assert.Equal("three\n", await RunAsync(third, "echo three"));
		await first.DisposeAsync();
		await ConnectionsAsync(server, 1);
		Assert.Equal("four\n", await RunAsync(second, "echo four"));
	}

	// An old connection that nobody has any more is ended at once, not after the idle time.
	[Fact]
	[Trait("Case", "TC-BROKER-021")]
	public async Task OldConnectionWithoutAClient_EndsWhenTheCredentialsChange()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		ISshConnection first = await ConnectAsync(server, Sharing);
		await first.DisposeAsync();
		_resolver.RotateKey();

		await ConnectAsync(server, Sharing);

		Assert.Equal(2, server.Authentications);
		await ConnectionsAsync(server, 1);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-021")]
	public async Task ConnectionBeingMadeWithOtherCredentials_IsNotWaitedFor()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int calls = 0;
		_resolver.BeforePassword = () =>
		{
			if (Interlocked.Increment(ref calls) > 1)
			{
				return Task.CompletedTask;
			}

			asked.SetResult();

			return answer.Task;
		};
		Task<ISshConnection> first = ConnectAsync(server, Sharing);
		await asked.Task.WaitAsync(Token);
		_resolver.PasswordVersion++;

		ISshConnection second = await ConnectAsync(server, Sharing);

		Assert.False(first.IsCompleted);
		answer.SetResult();
		Assert.Equal("one\n", await RunAsync(await first, "echo one"));
		Assert.Equal("two\n", await RunAsync(second, "echo two"));
		Assert.Equal(2, server.Authentications);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-022")]
	public async Task CredentialThatCannotBeCompared_IsNeverShared()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		_resolver.Change = (_, identity) => ValueTask.FromResult<SshConnectionIdentity?>(identity with
		{
			Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(_resolver)] },
		});

		ISshConnection first = await ConnectAsync(server, Sharing);
		ISshConnection second = await ConnectAsync(server, Sharing);

		Assert.Equal(2, server.Authentications);
		Assert.Equal("one\n", await RunAsync(first, "echo one"));
		Assert.Equal("two\n", await RunAsync(second, "echo two"));
		await second.DisposeAsync();
		await ConnectionsAsync(server, 1);
		Assert.Equal("three\n", await RunAsync(first, "echo three"));
		await first.DisposeAsync();
		await ConnectionsAsync(server, 0);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-023")]
	public void KeyMethods_SayWhichKeyTheyHoldAndNothingElse()
	{
		using ECDsa one = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using ECDsa other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey key = new(one);
		using SshEcdsaPrivateKey same = new(one);
		using SshEcdsaPrivateKey different = new(other);

		Assert.Equal(Identity(new SshPublicKeyAuthenticationMethod(key)), Identity(new SshPublicKeyAuthenticationMethod(same)));
		Assert.NotEqual(Identity(new SshPublicKeyAuthenticationMethod(key)), Identity(new SshPublicKeyAuthenticationMethod(different)));
		Assert.NotEqual(Identity(new SshPublicKeyAuthenticationMethod(key)), Identity(new SshPublicKeyAuthenticationMethod(key, different)));
		Assert.Equal(Identity(new SshHostBasedAuthenticationMethod(key, "client", "carol")), Identity(new SshHostBasedAuthenticationMethod(same, "client", "carol")));
		Assert.NotEqual(Identity(new SshHostBasedAuthenticationMethod(key, "client", "carol")), Identity(new SshHostBasedAuthenticationMethod(key, "client", "dave")));
		Assert.NotEqual(Identity(new SshHostBasedAuthenticationMethod(key, "client", "carol")), Identity(new SshHostBasedAuthenticationMethod(key, "other", "carol")));

		// A secret cannot be told from another without being read, so its methods say nothing.
		Assert.False(typeof(ISshComparableAuthenticationMethod).IsAssignableFrom(typeof(SshPasswordAuthenticationMethod)));
		Assert.False(typeof(ISshComparableAuthenticationMethod).IsAssignableFrom(typeof(SshKeyboardInteractiveAuthenticationMethod)));

		static byte[] Identity(ISshComparableAuthenticationMethod method) => method.CredentialIdentity.ToArray();
	}

	private async Task ConnectionsAsync(BrokerServer server, int count)
	{
		while (server.Connections != count)
		{
			await Task.Delay(10, Token);
		}
	}
}
