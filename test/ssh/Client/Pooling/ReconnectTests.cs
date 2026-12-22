// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;
using GoldBull.Ssh.TestKit.Time;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>Making lost pooled connections again, and never repeating work that was lost with them.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client the lease came from disposes what a test leaves open.")]
public sealed partial class ReconnectTests : IDisposable
{
	private static readonly TimeSpan _quiet = TimeSpan.FromMilliseconds(200);

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ReconnectTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CLIENT-022")]
	public void BuiltInPolicy_DoublesTheDelayUpToTheCap()
	{
		SshBackoffReconnectPolicy policy = new(Options(), new NoJitter());

		double[] delays = [.. Enumerable.Range(1, 7).Select(number => policy.GetDelay(Attempt(number))?.TotalSeconds ?? -1)];

		Assert.Equal([1d, 2d, 4d, 8d, 16d, 30d, 30d], delays);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-022")]
	public async Task Success_StartsTheAttemptCountAgain()
	{
		RecordingReconnectPolicy policy = new(TimeSpan.FromMilliseconds(10));
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, Reconnecting(policy));
		await RentAndReturnAsync(client, PoolClient.Identity());
		SshConnection first = await server.ConnectionAsync(0, Token);

		server.Connector.Refusing = true;
		await first.DisposeAsync();
		await server.Connector.WaitForAttemptsAsync(3, Token);
		server.Connector.Refusing = false;
		SshConnection second = await server.ConnectionAsync(1, Token);
		int refused = policy.Attempts.Count;
		await second.DisposeAsync();
		await server.ConnectionAsync(2, Token);

		int[] numbers = [.. policy.Attempts.Select(static attempt => attempt.Number)];
		Assert.Equal(Enumerable.Range(1, refused), numbers.Take(refused));
		Assert.Equal(1, numbers[refused]);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-023")]
	public async Task AuthenticationFailure_EndsTheAttempts()
	{
		RecordingReconnectPolicy policy = new(TimeSpan.Zero);
		await using ServingServer server = new();
		using RecordingLoggerFactory log = new();
		await using TestClient client = PoolClient.Create(server, Reconnecting(policy), log: log);
		SshConnectionIdentity identity = PoolClient.Identity();
		await RentAndReturnAsync(client, identity);
		SshConnection served = await server.ConnectionAsync(0, Token);

		server.Answer = static _ => [SshAuthenticationMessages.Failure(["password"], partialSuccess: false)];
		await served.DisposeAsync();
		await server.Connector.WaitForAttemptsAsync(2, Token);
		await Task.Delay(_quiet, Token);

		Assert.Equal(2, server.Connector.Attempts);
		Assert.Single(policy.Attempts);
		Assert.Contains(log.Entries, static entry => entry.Level == LogLevel.Warning
			&& entry.Message.Contains("refused", StringComparison.Ordinal)
			&& entry.Message.Contains(nameof(SshAuthenticationException), StringComparison.Ordinal));
		await Assert.ThrowsAsync<SshAuthenticationException>(() => client.Pool.RentAsync(identity, Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-024")]
	public async Task ChangedHostKey_EndsTheAttempts()
	{
		RecordingReconnectPolicy policy = new(TimeSpan.Zero);
		await using ServingServer server = new();
		await using ServingServer replaced = new();
		await using TestClient client = PoolClient.Create(server, Reconnecting(policy));
		SshConnectionIdentity identity = PoolClient.Identity() with
		{
			HostTrust = new SshHostTrust { Verifier = new SshKnownHostVerifier(new MemoryKnownHostStore(server.Server.Entry())) },
		};
		await RentAndReturnAsync(client, identity);
		SshConnection served = await server.ConnectionAsync(0, Token);

		server.Connector.Target = replaced.Server.Connector;
		await served.DisposeAsync();
		await server.Connector.WaitForAttemptsAsync(2, Token);
		await Task.Delay(_quiet, Token);

		Assert.Equal(2, server.Connector.Attempts);
		await Assert.ThrowsAsync<SshHostKeyChangedException>(() => client.Pool.RentAsync(identity, Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-025")]
	public async Task LostTogether_NoMoreThanTheLimitAreMadeAtOnce()
	{
		const int TARGETS = 48;
		const int LIMIT = 16;
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, Reconnecting(new RecordingReconnectPolicy(TimeSpan.Zero), LIMIT));

		for (int target = 0; target < TARGETS; target++)
		{
			await RentAndReturnAsync(client, PoolClient.Identity($"target-{target}.example"));
		}

		await server.ConnectionAsync(TARGETS - 1, Token);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		server.Connector.Gate = release.Task;

		await server.DropAsync();
		await server.Connector.WaitForAttemptsAsync(TARGETS + LIMIT, Token);
		await Task.Delay(_quiet, Token);

		Assert.Equal(LIMIT, server.Connector.MostHeld);
		release.SetResult();
		await server.ConnectionAsync((2 * TARGETS) - 1, Token);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-025")]
	public void BuiltInPolicy_SpreadsTheStarts()
	{
		SshBackoffReconnectPolicy policy = new(Options(), new Random(1234));

		TimeSpan?[] delays = [.. Enumerable.Range(0, 10).Select(_ => policy.GetDelay(Attempt(3)))];

		Assert.True(delays.Distinct().Count() > 1);
		Assert.All(delays, delay => Assert.InRange(delay ?? TimeSpan.Zero, TimeSpan.FromTicks(1), TimeSpan.FromSeconds(30)));
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-026")]
	public async Task LostCommand_IsReported_AndNotRunAgain()
	{
		ProgramDouble program = new();
		await using ServingServer server = new(program.Configure);
		await using TestClient client = PoolClient.Create(server, Reconnecting(new RecordingReconnectPolicy(TimeSpan.Zero)));
		SshSessionClient sessions = new();
		ISshChannel channel = await client.Pool.OpenChannelAsync(PoolClient.Identity(), SshChannelTypes.SESSION, cancellationToken: Token);
		await using ISshRemoteProgram running = await sessions.StartCommandAsync(channel, "backup", cancellationToken: Token);
		SshConnection served = await server.ConnectionAsync(0, Token);

		await served.DisposeAsync();

		await Assert.ThrowsAsync<SshDisconnectedException>(() => running.Completion.WaitAsync(Token));
		await server.ConnectionAsync(1, Token);
		await Task.Delay(_quiet, Token);
		Assert.Single(program.TakeRequests(), static request => request.Name == SshSessionRequestNames.EXEC);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-027")]
	public async Task AttemptLimit_EndsTheAttempts()
	{
		await using ServingServer server = new();
		using RecordingLoggerFactory log = new();
		await using TestClient client = PoolClient.Create(
			server,
			builder => builder.UpdateReconnectOptions(TestClient.OWNER, static options =>
			{
				options.Enabled = true;
				options.FirstDelay = TimeSpan.FromMilliseconds(1);
				options.MaximumDelay = TimeSpan.FromMilliseconds(1);
				options.MaximumAttempts = 5;
			}),
			log: log);
		SshConnectionIdentity identity = PoolClient.Identity();
		await RentAndReturnAsync(client, identity);
		SshConnection served = await server.ConnectionAsync(0, Token);

		server.Connector.Refusing = true;
		await served.DisposeAsync();
		await server.Connector.WaitForAttemptsAsync(6, Token);
		await Task.Delay(_quiet, Token);

		Assert.Equal(6, server.Connector.Attempts);
		Assert.Contains(log.Entries, static entry => entry.Message.Contains("gave up after 5 attempts", StringComparison.Ordinal));
		await Assert.ThrowsAsync<SshCarrierException>(() => client.Pool.RentAsync(identity, Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-028")]
	public async Task PolicyThatFails_IsLoggedByItsTypeOnly()
	{
		const string MESSAGE = "canary-policy-4410";
		await using ServingServer server = new();
		using RecordingLoggerFactory log = new();
		await using TestClient client = PoolClient.Create(server, Reconnecting(new ThrowingReconnectPolicy(MESSAGE)), log: log);
		await RentAndReturnAsync(client, PoolClient.Identity());
		SshConnection served = await server.ConnectionAsync(0, Token);

		await served.DisposeAsync();
		while (!log.Entries.Any(static entry => entry.Level == LogLevel.Warning
			&& entry.Message.Contains(nameof(InvalidOperationException), StringComparison.Ordinal)))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(5), Token);
		}

		Assert.DoesNotContain(log.Entries, static entry => entry.Message.Contains(MESSAGE, StringComparison.Ordinal));
	}

	private sealed class ThrowingReconnectPolicy(string message) : ISshReconnectPolicy
	{
		public TimeSpan? GetDelay(SshReconnectAttempt attempt) => throw new InvalidOperationException(message);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-028")]
	public async Task PolicyWithoutADelay_IsStillKeptApart()
	{
		ManualTimeProvider time = new();
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, Reconnecting(new RecordingReconnectPolicy(TimeSpan.Zero)), time);
		await RentAndReturnAsync(client, PoolClient.Identity());
		SshConnection served = await server.ConnectionAsync(0, Token);

		await served.DisposeAsync();
		await Task.Delay(_quiet, Token);
		Assert.Equal(1, server.Connector.Attempts);

		time.Advance(TimeSpan.FromMilliseconds(100));
		await server.ConnectionAsync(1, Token);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-028")]
	public async Task ConsumerPolicies_DecideReuseAndDelay()
	{
		NeverReusing pool = new();
		RecordingReconnectPolicy reconnect = new(delay: null);
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, builder =>
		{
			Reconnecting(reconnect)(builder);
			builder.UsePoolPolicy(TestClient.OWNER, pool);
		});
		SshConnectionIdentity identity = PoolClient.Identity();
		await RentAndReturnAsync(client, identity);
		await RentAndReturnAsync(client, identity);
		Assert.Equal(2, server.Connector.Attempts);
		Assert.NotEqual(0, pool.Calls);
		SshConnection served = await server.ConnectionAsync(1, Token);

		await served.DisposeAsync();
		await Task.Delay(_quiet, Token);

		Assert.NotEmpty(reconnect.Attempts);
		Assert.Equal(2, server.Connector.Attempts);
	}

	public void Dispose() => _timeout.Dispose();

	private static SshReconnectOptions Options() =>
		new() { Enabled = true, FirstDelay = TimeSpan.FromSeconds(1), MaximumDelay = TimeSpan.FromSeconds(30) };

	private static SshReconnectAttempt Attempt(int number) =>
		new() { Identity = PoolClient.Identity(), Number = number, Error = new SshDisconnectedException() };

	private static Action<ISshClientBuilder> Reconnecting(ISshReconnectPolicy policy, int concurrentAttempts = 16) => builder => builder
		.UseReconnectPolicy(TestClient.OWNER, policy)
		.UpdateReconnectOptions(TestClient.OWNER, options =>
		{
			options.Enabled = true;
			options.MaximumConcurrentAttempts = concurrentAttempts;
		});

	private async Task RentAndReturnAsync(TestClient client, SshConnectionIdentity identity)
	{
		ISshConnectionLease lease = await client.Pool.RentAsync(identity, Token);
		await lease.DisposeAsync();
	}
}
