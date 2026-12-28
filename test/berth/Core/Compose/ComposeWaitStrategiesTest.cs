#nullable enable

using System.Threading.Tasks;

using GoldBull.Berth.Compose;
using GoldBull.Berth.Containers;

namespace GoldBull.Berth.Tests.Compose;

public sealed class ComposeWaitStrategiesTest
{
	[Theory]
	[InlineData(TestcontainersHealthStatus.Starting, false)]
	[InlineData(TestcontainersHealthStatus.Healthy, true)]
	public async Task HealthIsAwaited(TestcontainersHealthStatus health, bool ready)
	{
		IContainer container = Mock.Of<IContainer>(instance => instance.Health == health);

		Assert.Equal(ready, await new UntilComposeServiceIsHealthy().UntilAsync(container));
	}

	[Theory]
	[InlineData(TestcontainersHealthStatus.Unhealthy)]
	[InlineData(TestcontainersHealthStatus.None)]
	public async Task AContainerThatCannotBecomeHealthyFails(TestcontainersHealthStatus health)
	{
		IContainer container = Mock.Of<IContainer>(instance => instance.Health == health);

		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => new UntilComposeServiceIsHealthy().UntilAsync(container));
	}

	[Theory]
	[InlineData(TestcontainersStates.Running, false)]
	[InlineData(TestcontainersStates.Exited, true)]
	public async Task TheEndOfAContainerIsAwaited(TestcontainersStates state, bool ready)
	{
		IContainer container = Mock.Of<IContainer>(instance => instance.State == state);

		Assert.Equal(ready, await new UntilComposeServiceHasEnded().UntilAsync(container));
	}
}
