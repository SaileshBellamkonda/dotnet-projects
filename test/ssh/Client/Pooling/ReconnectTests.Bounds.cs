// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Doubles;
using GoldBull.Ssh.TestKit.Time;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>What ends the attempts, and the settings that are refused.</summary>
public sealed partial class ReconnectTests
{
	[Fact]
	[Trait("Case", "TC-CLIENT-027")]
	public async Task AttemptLimit_HoldsForAPolicyOfTheApplication()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, static builder => builder
			.UseReconnectPolicy(TestClient.OWNER, new RecordingReconnectPolicy(TimeSpan.Zero))
			.UpdateReconnectOptions(TestClient.OWNER, static options =>
			{
				options.Enabled = true;
				options.MaximumAttempts = 3;
			}));
		await RentAndReturnAsync(client, PoolClient.Identity());
		SshConnection served = await server.ConnectionAsync(0, Token);
		server.Connector.Refusing = true;

		await served.DisposeAsync();

		await server.Connector.WaitForAttemptsAsync(4, Token);
		await Task.Delay(_quiet, Token);
		Assert.Equal(4, server.Connector.Attempts);
	}

	// A server that ends unused connections would otherwise have them made again for ever.
	[Fact]
	[Trait("Case", "TC-CLIENT-022")]
	public async Task RestoredConnection_KeepsTheIdleTimeOfTheLostOne()
	{
		ManualTimeProvider time = new();
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(
			server,
			static builder => builder
				.UseReconnectPolicy(TestClient.OWNER, new RecordingReconnectPolicy(TimeSpan.Zero))
				.UpdateReconnectOptions(TestClient.OWNER, static options => options.Enabled = true)
				.UpdatePoolOptions(TestClient.OWNER, static options => options.IdleTimeout = TimeSpan.FromMinutes(1)),
			time);
		await RentAndReturnAsync(client, PoolClient.Identity());
		SshConnection first = await server.ConnectionAsync(0, Token);
		time.Advance(TimeSpan.FromSeconds(50));
		await first.DisposeAsync();

		// A pool waits a moment before an attempt, also for a policy that asks for none.
		while (server.Connector.Attempts < 2)
		{
			time.Advance(TimeSpan.FromMilliseconds(100));
			await Task.Delay(20, Token);
		}

		SshConnection restored = await server.ConnectionAsync(1, Token);
		await Task.Delay(_quiet, Token);

		time.Advance(TimeSpan.FromSeconds(11));

		await restored.Closed.WaitAsync(Token);
		await Task.Delay(_quiet, Token);
		Assert.Equal(2, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-017")]
	public async Task DisposingTheClient_EndsAnAttemptThatIsWaiting()
	{
		RecordingReconnectPolicy policy = new(TimeSpan.FromHours(1));
		await using ServingServer server = new();
		TestClient client = PoolClient.Create(server, builder => builder
			.UseReconnectPolicy(TestClient.OWNER, policy)
			.UpdateReconnectOptions(TestClient.OWNER, static options => options.Enabled = true)
			.UpdatePoolOptions(TestClient.OWNER, static options => options.ShutdownTimeout = Timeout.InfiniteTimeSpan));
		await RentAndReturnAsync(client, PoolClient.Identity());
		SshConnection served = await server.ConnectionAsync(0, Token);
		await served.DisposeAsync();

		while (policy.Attempts.IsEmpty)
		{
			await Task.Delay(5, Token);
		}

		await client.DisposeAsync().AsTask().WaitAsync(Token);

		Assert.Equal(1, server.Connector.Attempts);
	}

	[Theory]
	[InlineData("first-delay")]
	[InlineData("delays")]
	[InlineData("attempts")]
	[InlineData("concurrent")]
	[InlineData("interval")]
	[InlineData("missed")]
	[Trait("Case", "TC-CLIENT-033")]
	public async Task SettingsOutOfRange_AreRefused(string setting)
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, builder => builder
			.UpdateReconnectOptions(TestClient.OWNER, options =>
			{
				options.FirstDelay = setting == "first-delay" ? TimeSpan.Zero : TimeSpan.FromSeconds(2);
				options.MaximumDelay = setting == "delays" ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(3);
				options.MaximumAttempts = setting == "attempts" ? 0 : null;
				options.MaximumConcurrentAttempts = setting == "concurrent" ? 0 : 1;
			})
			.UpdateKeepaliveOptions(TestClient.OWNER, options =>
			{
				options.Interval = setting == "interval" ? TimeSpan.Zero : TimeSpan.FromSeconds(1);
				options.MaximumMissedReplies = setting == "missed" ? 0 : 1;
			}));

		Assert.Throws<OptionsValidationException>(() => client.Pool);
	}
}
