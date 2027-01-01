// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Client.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>A pool asks the connect middleware once for each real connection and takes its refusal as final.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefusedRetryTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Probe<SshConnectMiddlewareContext> _probe = new();
	private readonly ManualTimeProvider _time = new();

	// One instance: a pool shares a connection among those who ask with the same credentials.
	private readonly SshConnectionIdentity _identity = TestClient.Identity();

	public RefusedRetryTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWCLI-010")]
	public async Task PoolWithAReconnectPolicy_FailsEveryCallerOnce()
	{
		await using ServingServer server = new();
		await using TestClient client = Client(server);
		TaskCompletionSource everyoneWaits = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_probe.Behaviour = async (_, _, _) => await everyoneWaits.Task;

		Task<ISshConnectionLease>[] rents = [.. Enumerable.Range(0, 3).Select(_ => RentAsync(client, Token))];
		everyoneWaits.SetResult();

		foreach (Task<ISshConnectionLease> rent in rents)
		{
			await Assert.ThrowsAsync<SshClientMiddlewareRefusedException>(() => rent);
		}

		_time.Advance(TimeSpan.FromHours(1));
		Assert.Single(_probe.Calls);
		Assert.Equal(0, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-010")]
	public async Task RefusedReconnect_IsNotTriedAgain()
	{
		await using ServingServer server = new();
		await using TestClient client = Client(server);
		await using ISshConnectionLease lease = await RentAsync(client, Token);
		_probe.Refuse();

		await server.DropAsync();
		// The pool waits on the clock before it tries.
		await UntilAsync(() =>
		{
			_time.Advance(TimeSpan.FromSeconds(1));

			return _probe.Calls.Count == 2;
		}, Token);

		for (int round = 0; round < 20; round++)
		{
			_time.Advance(TimeSpan.FromHours(1));
			await Task.Delay(5, Token);
		}

		Assert.Equal(2, _probe.Calls.Count);
		Assert.Equal(1, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-011")]
	public async Task Leases_DoNotAskAgain()
	{
		await using ServingServer server = new();
		await using TestClient client = Client(server);

		ISshConnectionLease first = await RentAsync(client, Token);
		await first.DisposeAsync();
		ISshConnectionLease second = await RentAsync(client, Token);
		Assert.Single(_probe.Calls);

		Task closed = second.Connection.Closed;
		await server.DropAsync();
		await closed.WaitAsync(Token);
		await second.DisposeAsync();
		await UntilAsync(() =>
		{
			_time.Advance(TimeSpan.FromSeconds(1));

			return _probe.Calls.Count == 2;
		}, Token);
		await using ISshConnectionLease third = await RentAsync(client, Token);

		Assert.Equal(2, _probe.Calls.Count);
	}

	private TestClient Client(ServingServer server) => new(
		server.Connector,
		builder =>
		{
			builder.ConfigureAuthentication(authentication =>
				authentication.UseKnownHostStore(TestClient.OWNER, new MemoryKnownHostStore(server.Server.Entry())));
			builder.AddMiddleware(TestClient.OWNER, "gate", _probe);
			builder.UpdateReconnectOptions(TestClient.OWNER, static options => options.Enabled = true);
		},
		services => services.AddSingleton<TimeProvider>(_time));

	private async Task<ISshConnectionLease> RentAsync(TestClient client, CancellationToken cancellationToken = default) =>
		await client.Pool.RentAsync(_identity, cancellationToken);

	private static async Task UntilAsync(Func<bool> done, CancellationToken cancellationToken = default)
	{
		while (!done())
		{
			await Task.Delay(5, cancellationToken);
		}
	}
}
