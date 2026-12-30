// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Platform.Linux;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public abstract class WaitStrategyModeTest : IAsyncLifetime
{
	private readonly IContainer _container;

	private WaitStrategyModeTest(WaitStrategyMode waitStrategyMode)
	{
		_container = new ContainerBuilder(CommonImages.Alpine)
			.WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new WaitUntil(), o => o.WithMode(waitStrategyMode)))
			.Build();
	}

	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	public async ValueTask DisposeAsync()
	{
		await _container.DisposeAsync()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	protected virtual ValueTask DisposeAsyncCore() => _container.DisposeAsync();

	public sealed class WaitStrategyModeRunningTest : WaitStrategyModeTest
	{
		public WaitStrategyModeRunningTest()
			: base(WaitStrategyMode.Running)
		{
		}

		[Fact]
		public async Task StartAsyncShouldNotSucceedWhenContainerIsNotRunning()
		{
			Exception? exception = await Record.ExceptionAsync(() => _container.StartAsync(TestContext.Current.CancellationToken))
				.ConfigureAwait(true);

			Assert.NotNull(exception);
			Assert.IsType<ContainerNotRunningException>(exception);
		}
	}

	public sealed class WaitStrategyModeOneShotTest : WaitStrategyModeTest
	{
		public WaitStrategyModeOneShotTest()
			: base(WaitStrategyMode.OneShot)
		{
		}

		[Fact]
		public async Task StartAsyncShouldSucceedWhenContainerIsNotRunning()
		{
			Exception? exception = await Record.ExceptionAsync(() => _container.StartAsync(TestContext.Current.CancellationToken))
				.ConfigureAwait(true);

			Assert.Null(exception);
		}
	}

	private sealed class WaitUntil : IWaitUntil
	{
		public Task<bool> UntilAsync(IContainer container) => Task.FromResult(ContainerStates.Exited.Equals(container.State));
	}
}
