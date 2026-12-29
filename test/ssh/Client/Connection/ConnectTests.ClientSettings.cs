// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>What the registrations and settings of a client change about a connect.</summary>
public sealed partial class ConnectTests
{
	[Fact]
	[Trait("Case", "TC-TRUST-002")]
	public async Task RefusingUnverifiedHostKeys_AsksNoPolicy()
	{
		AcceptingUnknownKeys policy = new();
		await using TestServer server = new();
		await using TestClient client = new(server.Connector, builder => builder
			.UseUnknownHostKeyPolicy(TestClient.OWNER, policy)
			.UpdateAuthenticationOptions(TestClient.OWNER, static options => options.RefuseUnverifiedHostKeys = true));
		Task<SshConnection> accepted = server.AcceptAsync(Token);

		SshHostKeyException failure = await Assert.ThrowsAsync<SshHostKeyException>(() => client.ConnectAsync(TestClient.Identity(), Token));

		Assert.Equal(SshHostKeyDecision.Unknown, failure.Decision);
		Assert.Equal(0, policy.Calls);
		await Assert.ThrowsAnyAsync<SshException>(() => accepted);
		Assert.Empty(server.AuthenticationRequests);
	}

	[Fact]
	[Trait("Case", "TC-CONNECT-006")]
	public async Task ServerThatNeverAnswersTheLogin_FailsAfterTheAuthenticationTimeout()
	{
		ManualTimeProvider clock = new();
		await using TestServer server = new();
		await using TestClient client = new(server.Connector, register: services => services.AddSingleton<TimeProvider>(clock));
		Task<ISshConnection> connect = client.ConnectAsync(TestClient.Identity(server, new PasswordMethod(TestServer.PASSWORD)), Token);
		SshTransport transport = await server.AcceptTransportAsync(await server.Connector.AcceptAsync(Token), Token);
		await transport.AcceptServiceAsync(Token);
		await transport.ReceiveAsync(Token);

		clock.Advance(new SshLimits().AuthenticationTimeout);

		SshDisconnectedException failure = await Assert.ThrowsAsync<SshDisconnectedException>(() => connect);
		Assert.Equal(SshDisconnectReason.ByApplication, failure.DisconnectReason);
		await transport.Closed.WaitAsync(Token);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-FEAT-001")]
	public async Task RegisteredMethod_IsUsed_WhenTheIdentityNamesNone(bool fromFactory)
	{
		await using TestServer server = new();
		await using TestClient client = new(server.Connector, builder => _ = fromFactory
			? builder.AddAuthenticationMethod(TestClient.OWNER, "password", static _ => new PasswordMethod(TestServer.PASSWORD))
			: builder.AddAuthenticationMethod(TestClient.OWNER, new PasswordMethod(TestServer.PASSWORD)));
		Task<SshConnection> accepted = server.AcceptAsync(Token);

		await using ISshConnection connection = await client.ConnectAsync(NamingNoMethod(server), Token);
		await accepted;

		Assert.Single(server.AuthenticationRequests, static method => method == "password");
	}

	[Fact]
	[Trait("Case", "TC-FEAT-006")]
	public async Task RemovedMethod_IsNotUsed()
	{
		await using TestServer server = new();
		await using TestClient client = new(server.Connector, builder => builder
			.AddAuthenticationMethod(TestClient.OWNER, new PasswordMethod(TestServer.PASSWORD))
			.RemoveAuthenticationMethod(TestClient.OWNER, "password"));
		Task<SshConnection> accepted = server.AcceptAsync(Token);

		await Assert.ThrowsAsync<SshAuthenticationException>(() => client.ConnectAsync(NamingNoMethod(server), Token));

		Assert.DoesNotContain("password", server.AuthenticationRequests);
		await Assert.ThrowsAnyAsync<SshException>(() => accepted);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-010")]
	public async Task MethodTheOptionsDoNotAllow_IsNotTried()
	{
		await using TestServer server = new();
		await using TestClient client = new(server.Connector, builder => builder
			.UpdateAuthenticationOptions(TestClient.OWNER, static options => options.AllowedMethods.Add("publickey")));
		Task<SshConnection> accepted = server.AcceptAsync(Token);

		await Assert.ThrowsAsync<SshAuthenticationException>(
			() => client.ConnectAsync(TestClient.Identity(server, new PasswordMethod(TestServer.PASSWORD)), Token));

		Assert.DoesNotContain("password", server.AuthenticationRequests);
		await Assert.ThrowsAnyAsync<SshException>(() => accepted);
	}

	private static SshConnectionIdentity NamingNoMethod(TestServer server) => new()
	{
		HostName = TestServer.HOST,
		UserName = TestServer.USER,
		HostTrust = new SshHostTrust { Verifier = new SshKnownHostVerifier(new MemoryKnownHostStore(server.Entry())) },
	};
}
