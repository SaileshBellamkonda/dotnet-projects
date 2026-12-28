#nullable enable

using System.Collections.Generic;
using System.Linq;

using GoldBull.Berth.Compose;
using GoldBull.Berth.Configurations;

namespace GoldBull.Berth.Tests.Compose;

public sealed class ComposeResourcesTest
{
	private const string Running = "UntilContainerIsRunning";

	private const string Healthy = "UntilComposeServiceIsHealthy";

	private const string Ended = "UntilComposeServiceHasEnded";

	private const string Logged = "UntilMessageIsLogged";

	[Fact]
	public void APortAndAStrategyOfTheUserDoNotTakeThePlaceOfTheHealthCheck()
	{
		IWaitForContainerOS own = Wait.ForUnixContainer().UntilMessageIsLogged("ready");

		WaitStrategy[] waits = WaitsOf(Plan(ComposePlatform.Linux) with { AwaitHealthy = true, AwaitPorts = [5432], Waits = [own] });

		// The health check first, so that an unhealthy container fails at once.
		Assert.Equal([Running, Healthy, "UntilInternalTcpPortIsAvailableOnUnix", Running, Logged], waits.Select(Name));
	}

	[Fact]
	public void AServiceAwaitedAsHealthyAndAsEndedIsAwaitedForBoth()
		=> Assert.Equal([Running, Healthy, Ended], WaitsOf(Plan(ComposePlatform.Linux) with { AwaitHealthy = true, AwaitCompleted = true }).Select(Name));

	[Fact]
	public void TheEndIsStillAwaitedWithAStrategyOfTheUser()
	{
		IWaitForContainerOS own = Wait.ForUnixContainer().UntilMessageIsLogged("migrated");

		WaitStrategy[] waits = WaitsOf(Plan(ComposePlatform.Linux) with { AwaitCompleted = true, Waits = [own] });

		// Last, as a strategy of the user fails once the container ended.
		Assert.Equal([Running, Running, Logged, Ended], waits.Select(Name));
		// Checked once per turn, the running checks and the end do not fail a service that has already ended.
		Assert.All(waits.Where(wait => Name(wait) != Logged), wait => Assert.Equal(WaitStrategyMode.OneShot, wait.Mode));
	}

	[Fact]
	public void EveryStrategyOfTheUserKeepsItsOwnSettings()
	{
		IWaitForContainerOS first = Wait.ForUnixContainer().UntilMessageIsLogged("one", static strategy => strategy.WithRetries(7).WithInterval(TimeSpan.FromSeconds(2)));
		IWaitForContainerOS second = Wait.ForUnixContainer().UntilMessageIsLogged("two", static strategy => strategy.WithTimeout(TimeSpan.FromSeconds(30)).WithMode(WaitStrategyMode.OneShot));

		WaitStrategy[] waits = WaitsOf(Plan(ComposePlatform.Linux) with { Waits = [first, second] });

		Assert.All(first.Build().Concat(second.Build()), own => Assert.Contains(own, waits));
		WaitStrategy[] logged = [.. waits.Where(wait => Name(wait) == Logged)];
		Assert.Equal((7, TimeSpan.FromSeconds(2)), (logged[0].Retries, logged[0].Interval));
		Assert.Equal((TimeSpan.FromSeconds(30), WaitStrategyMode.OneShot), (logged[1].Timeout, logged[1].Mode));
	}

	[Fact]
	public void TheExposedPortsOfAWindowsServiceAreAwaitedAsWindowsDoes()
	{
		IWaitForContainerOS own = Wait.ForWindowsContainer().UntilMessageIsLogged("ready");

		WaitStrategy[] waits = WaitsOf(Plan(ComposePlatform.Windows) with { AwaitPorts = [80, 81], Waits = [own] });

		Assert.Equal([Running, "UntilInternalTcpPortIsAvailableOnWindows", "UntilInternalTcpPortIsAvailableOnWindows", Running, Logged], waits.Select(Name));
	}

	[Fact]
	public void AServiceThatNothingAwaitsIsOnlyAwaitedToRun()
		=> Assert.Equal([Running], WaitsOf(Plan(ComposePlatform.Linux)).Select(Name));

	// The builder is not built, which would need an engine.
	private static WaitStrategy[] WaitsOf(ComposeServicePlan plan)
	{
		ContainerBuilder builder = new ComposeResources(new ComposeConfiguration()).CreateBuilder(plan, []);
		IEnumerable<WaitStrategy> waits = builder.AsDynamic().DockerResourceConfiguration.WaitStrategies;

		return [.. waits];
	}

	private static string Name(WaitStrategy strategy)
		=> ((object)strategy.AsDynamic()._waitUntil.RealObject).GetType().Name;

	private static ComposeServicePlan Plan(ComposePlatform platform)
		=> new()
		{
			Service = ComposeServices.Service("db", platform),
			Project = "project",
			Runtime = "wslc",
			ExternalNetworks = [],
			Aliases = [],
			Mounts = [],
			Ports = [],
		};
}
