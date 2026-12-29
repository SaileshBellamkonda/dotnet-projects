// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 4254 section 5.1.

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Pooling;

// What a pool bounds, and what it forgets again.
public sealed partial class PoolTests
{
	[Fact]
	[Trait("Case", "TC-CLIENT-013")]
	public async Task CallerPastTheBoundOfWaiters_FailsAtOnce()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, static builder => builder.UpdatePoolOptions(TestClient.OWNER, static options =>
		{
			options.MaximumConnections = 1;
			options.MaximumLeasesPerConnection = 1;
			options.MaximumWaiters = 1;
			options.RentTimeout = Timeout.InfiniteTimeSpan;
		}));
		SshConnectionIdentity identity = PoolClient.Identity();
		ISshConnectionLease held = await client.Pool.RentAsync(identity, Token);
		Task<ISshConnectionLease> waiting = client.Pool.RentAsync(identity, Token).AsTask();

		await Assert.ThrowsAsync<SshPoolExhaustedException>(() => client.Pool.RentAsync(identity, Token).AsTask());

		Assert.False(waiting.IsCompleted);
		await held.DisposeAsync();
		await (await waiting).DisposeAsync();
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-009")]
	public async Task ReturnedLease_GivesItsConnectionNoMore()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server);
		ISshConnectionLease lease = await client.Pool.RentAsync(PoolClient.Identity(), Token);

		await lease.DisposeAsync();

		Assert.Throws<ObjectDisposedException>(() => lease.Connection);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-008")]
	public async Task ShortageThatPassed_IsForgottenOnceTheConnectionIsUnused()
	{
		HoldingFirstOpen handler = new();
		await using ServingServer server = new(options =>
		{
			options.ChannelHandlers = [handler];
			options.Limits = new SshLimits { MaximumPendingChannelOpens = 1 };
		});
		await using TestClient client = PoolClient.Create(server, static builder => builder.UpdatePoolOptions(TestClient.OWNER, static options =>
		{
			options.MaximumConnectionsPerIdentity = 2;
			options.MaximumConnections = 1;
			options.RentTimeout = TimeSpan.FromSeconds(2);
		}));
		SshConnectionIdentity identity = PoolClient.Identity();
		Task<ISshChannel> pending = client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token).AsTask();
		await handler.Held.WaitAsync(Token);
		SshChannelOpenException refusal = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token).AsTask());
		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refusal.FailureReason);

		handler.Release();
		await (await pending).DisposeAsync();

		await using ISshChannel first = await client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token);
		await using ISshChannel second = await client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token);
		Assert.Equal(1, server.Connector.Attempts);
	}

	private sealed class HoldingFirstOpen : ISshChannelHandler
	{
		private readonly TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private int _opens;

		public Task Held => _held.Task;

		public string ChannelType => SshChannelTypes.SESSION;

		public void Release() => _released.TrySetResult();

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			if (Interlocked.Increment(ref _opens) == 1)
			{
				_held.SetResult();
				await _released.Task.WaitAsync(cancellationToken);
			}

			ISshChannel channel = await request.AcceptAsync(options: null, cancellationToken);
			await channel.Closed.WaitAsync(cancellationToken);
		}
	}
}
