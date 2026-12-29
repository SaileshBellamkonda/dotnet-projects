// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Platform.Linux;

public sealed class WaitStrategyTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public Task WithTimeout() => Assert.ThrowsAsync<TimeoutException>(() => new ContainerBuilder(CommonImages.Alpine)
										  .WithEntrypoint(CommonCommands.SleepInfinity)
										  .WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(FailingWaitStrategy.Instance, o => o.WithTimeout(TimeSpan.FromSeconds(1))))
										  .Build()
										  .StartAsync(TestContext.Current.CancellationToken));

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public Task WithRetries() => Assert.ThrowsAsync<RetryLimitExceededException>(() => new ContainerBuilder(CommonImages.Alpine)
										  .WithEntrypoint(CommonCommands.SleepInfinity)
										  .WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(FailingWaitStrategy.Instance, o => o.WithRetries(1)))
										  .Build()
										  .StartAsync(TestContext.Current.CancellationToken));

	private sealed class FailingWaitStrategy : IWaitUntil
	{
		static FailingWaitStrategy()
		{
		}

		private FailingWaitStrategy()
		{
		}

		public static IWaitUntil Instance { get; }
			= new FailingWaitStrategy();

		public Task<bool> UntilAsync(IContainer container) => Task.FromResult(false);
	}
}
