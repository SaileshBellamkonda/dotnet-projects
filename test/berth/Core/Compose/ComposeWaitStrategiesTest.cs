namespace GoldBull.Berth.Tests.Compose;

public sealed class ComposeWaitStrategiesTest
{
	[Theory]
	[InlineData(ContainerHealthStatus.Starting, false)]
	[InlineData(ContainerHealthStatus.Healthy, true)]
	public async Task HealthIsAwaited(ContainerHealthStatus health, bool ready)
	{
		IContainer container = Mock.Of<IContainer>(instance => instance.Health == health);

		Assert.Equal(ready, await new UntilComposeServiceIsHealthy().UntilAsync(container));
	}

	[Theory]
	[InlineData(ContainerHealthStatus.Unhealthy)]
	[InlineData(ContainerHealthStatus.None)]
	public async Task AContainerThatCannotBecomeHealthyFails(ContainerHealthStatus health)
	{
		IContainer container = Mock.Of<IContainer>(instance => instance.Health == health);

		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => new UntilComposeServiceIsHealthy().UntilAsync(container));
	}

	[Theory]
	[InlineData(ContainerStates.Running, false)]
	[InlineData(ContainerStates.Exited, true)]
	public async Task TheEndOfAContainerIsAwaited(ContainerStates state, bool ready)
	{
		IContainer container = Mock.Of<IContainer>(instance => instance.State == state);

		Assert.Equal(ready, await new UntilComposeServiceHasEnded().UntilAsync(container));
	}
}
