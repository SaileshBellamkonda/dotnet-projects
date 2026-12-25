// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;
using GoldBull.Ssh.TestKit.Time;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>Keeping connections for use again, and never sharing one between identities that differ.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client the lease came from disposes what a test leaves open.")]
public sealed partial class PoolTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public PoolTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CLIENT-009")]
	public async Task SecondLeaseOfAnIdentity_UsesTheSameConnection()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = PoolClient.Identity();

		ISshConnection first = await RentAndReturnAsync(client, identity);
		ISshConnection second = await RentAndReturnAsync(client, identity);

		Assert.Same(first, second);
		Assert.Equal(1, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-010")]
	public async Task OtherCredentials_GetAConnectionOfTheirOwn()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server);

		await AssertNotSharedAsync(server, client, PoolClient.Identity(), PoolClient.Identity());
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-011")]
	public async Task OtherHostTrust_GetsAConnectionOfItsOwn()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = PoolClient.Identity();
		SshConnectionIdentity first = identity with { HostTrust = Trust(server) };

		await AssertNotSharedAsync(server, client, first, identity with { HostTrust = Trust(server) });
	}

	[Theory]
	[InlineData("user")]
	[InlineData("port")]
	[InlineData("host")]
	[Trait("Case", "TC-CLIENT-012")]
	public async Task OtherTarget_GetsAConnectionOfItsOwn(string difference)
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = PoolClient.Identity();
		SshConnectionIdentity other = difference switch
		{
			"user" => identity with { UserName = "another" },
			"port" => identity with { Port = 2222 },
			_ => identity with { HostName = "alias.example" },
		};

		await AssertNotSharedAsync(server, client, identity, other);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-013")]
	public async Task FullPool_ServesWaitersInOrder_ThenGivesUp()
	{
		ManualTimeProvider time = new();
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, TwoBusyAtMost, time);
		SshConnectionIdentity identity = PoolClient.Identity();
		ISshConnectionLease busy = await client.Pool.RentAsync(identity, Token);
		await client.Pool.RentAsync(identity, Token);
		Task<ISshConnectionLease> first = client.Pool.RentAsync(identity, Token).AsTask();
		Task<ISshConnectionLease> second = client.Pool.RentAsync(identity, Token).AsTask();

		await busy.DisposeAsync();
		await first.WaitAsync(Token);

		Assert.False(second.IsCompleted);
		time.Advance(TimeSpan.FromSeconds(5));
		await Assert.ThrowsAsync<SshPoolExhaustedException>(() => second.WaitAsync(Token));
		Assert.Equal(2, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-014")]
	public async Task CancelledWaiter_TakesNoPlace()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, TwoBusyAtMost);
		SshConnectionIdentity identity = PoolClient.Identity();
		ISshConnectionLease busy = await client.Pool.RentAsync(identity, Token);
		await client.Pool.RentAsync(identity, Token);
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<ISshConnectionLease> waiting = client.Pool.RentAsync(identity, caller.Token).AsTask();

		await caller.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
		await busy.DisposeAsync();

		await client.Pool.RentAsync(identity, Token).AsTask().WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-015")]
	public async Task IdleConnection_IsDisconnectedAndForgotten()
	{
		ManualTimeProvider time = new();
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(
			server,
			builder => builder.UpdatePoolOptions(TestClient.OWNER, static options => options.IdleTimeout = TimeSpan.FromMinutes(1)),
			time);
		SshConnectionIdentity identity = PoolClient.Identity();
		await RentAndReturnAsync(client, identity);
		SshConnection served = await server.ConnectionAsync(0, Token);

		// Not beyond the idle time: the close runs beside the advance, which would expire the time limit of its DISCONNECT.
		time.Advance(TimeSpan.FromMinutes(1));
		await served.Closed.WaitAsync(Token);

		SshDisconnectedException failure = await Assert.ThrowsAsync<SshDisconnectedException>(
			() => served.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token).AsTask());
		Assert.Equal(SshDisconnectReason.ByApplication, failure.Disconnect?.Reason);
		await RentAndReturnAsync(client, identity);
		Assert.Equal(2, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-016")]
	public async Task LostConnection_IsReplaced()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = PoolClient.Identity();
		ISshConnection lost = await RentAndReturnAsync(client, identity);
		await server.ConnectionAsync(0, Token);

		await server.DropAsync();
		await lost.Closed.WaitAsync(Token);
		ISshConnection next = await RentAndReturnAsync(client, identity);

		Assert.NotSame(lost, next);
		Assert.Equal(2, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-017")]
	public async Task DisposingTheClient_ClosesEverything()
	{
		ProgramDouble program = new();
		await using ServingServer server = new(program.Configure);
		TestClient client = PoolClient.Create(server);
		ISshConnectionPool pool = client.Pool;
		SshConnectionIdentity identity = PoolClient.Identity();
		ISshChannel channel = await pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token);
		SshConnection served = await server.ConnectionAsync(0, Token);

		await client.DisposeAsync().AsTask().WaitAsync(Token);

		await channel.Closed.WaitAsync(Token);
		await served.Closed.WaitAsync(Token);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => pool.RentAsync(identity, Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-034")]
	public async Task ConnectorOfTheIdentity_OpensTheCarrier()
	{
		await using ServingServer registered = new();
		await using ServingServer own = new();
		await using TestClient client = PoolClient.Create(registered);
		SshConnectionIdentity identity = PoolClient.Identity() with { CarrierConnector = own.Connector };

		await using ISshConnection connection = await client.ConnectAsync(identity, Token);

		Assert.Equal(1, own.Connector.Attempts);
		Assert.Equal(0, registered.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-034")]
	public async Task OtherConnector_GetsAConnectionOfItsOwn()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server);
		SwitchingConnector other = new(server.Server.Connector);
		SshConnectionIdentity identity = PoolClient.Identity();

		ISshConnection first = await RentAndReturnAsync(client, identity);
		ISshConnection second = await RentAndReturnAsync(client, identity with { CarrierConnector = other });

		Assert.NotSame(first, second);
		Assert.Equal(1, other.Attempts);
	}

	public void Dispose() => _timeout.Dispose();

	private static void TwoBusyAtMost(ISshClientBuilder builder) => builder.UpdatePoolOptions(TestClient.OWNER, static options =>
	{
		options.MaximumConnections = 2;
		options.MaximumLeasesPerConnection = 1;
		options.RentTimeout = TimeSpan.FromSeconds(5);
	});

	private static SshHostTrust Trust(ServingServer server) =>
		new() { Verifier = new SshKnownHostVerifier(new MemoryKnownHostStore(server.Server.Entry())) };

	private async Task AssertNotSharedAsync(ServingServer server, TestClient client, SshConnectionIdentity first, SshConnectionIdentity second)
	{
		ISshConnection one = await RentAndReturnAsync(client, first);
		ISshConnection other = await RentAndReturnAsync(client, second);

		Assert.NotSame(one, other);
		Assert.Equal(2, server.Connector.Attempts);
	}

	private async Task<ISshConnection> RentAndReturnAsync(TestClient client, SshConnectionIdentity identity)
	{
		await using ISshConnectionLease lease = await client.Pool.RentAsync(identity, Token);

		return lease.Connection;
	}
}
