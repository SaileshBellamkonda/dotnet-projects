#nullable enable

using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Compose;
using GoldBull.Berth.Configurations;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Models;
using GoldBull.Berth.Networks;
using GoldBull.Berth.Volumes;

namespace GoldBull.Berth.Tests.Compose;

public sealed class ComposeDeploymentTest
{
	private readonly Resources _resources = new();

	[Fact]
	public async Task AServiceStartsAfterTheOnesItDependsOn()
	{
		ComposeProject project = ComposeServices.Project(
			ComposeServices.Service("web").DependsOn("api"),
			ComposeServices.Service("api").DependsOn("db", ComposeCondition.Healthy),
			ComposeServices.Service("db"));

		await StartAsync(project);

		Assert.Equal(["start db", "start api", "start web"], _resources.Events.Where(static entry => entry.StartsWith("start", StringComparison.Ordinal)));
		Assert.True(_resources.Plans["db"].AwaitHealthy);
		Assert.False(_resources.Plans["api"].AwaitHealthy);
	}

	[Fact]
	public async Task AnUnhealthyDependencyFailsWithItsLog()
	{
		_resources.FailingService = "db";
		ComposeProject project = ComposeServices.Project(
			ComposeServices.Service("web").DependsOn("db", ComposeCondition.Healthy),
			ComposeServices.Service("db"));

		ComposeServiceFailedException exception = await Assert.ThrowsAsync<ComposeServiceFailedException>(() => StartAsync(project));

		Assert.Contains("log of db", exception.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("start web", _resources.Events);
	}

	[Theory]
	[InlineData(0, true)]
	[InlineData(3, false)]
	public async Task ACompletedDependencyHasToEndWithZero(int exitCode, bool starts)
	{
		_resources.ExitCode = exitCode;
		ComposeProject project = ComposeServices.Project(
			ComposeServices.Service("web").DependsOn("init", ComposeCondition.CompletedSuccessfully),
			ComposeServices.Service("init"));

		if (starts)
		{
			await StartAsync(project);
		}
		else
		{
			ComposeServiceFailedException exception = await Assert.ThrowsAsync<ComposeServiceFailedException>(() => StartAsync(project));
			Assert.Contains("log of init", exception.ToString(), StringComparison.Ordinal);
		}

		Assert.Equal(starts, _resources.Events.Contains("start web"));
		Assert.True(_resources.Plans["init"].AwaitCompleted);
	}

	[Fact]
	public async Task ServicesThatDependOnEachOtherInACircleFail()
	{
		ComposeProject project = ComposeServices.Project(ComposeServices.Service("a").DependsOn("b"), ComposeServices.Service("b").DependsOn("a"));

		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync(project));

		Assert.Empty(_resources.Events);
	}

	[Fact]
	public async Task OnlyARequiredDependencyHasToBePartOfTheProject()
	{
		await StartAsync(ComposeServices.Project(ComposeServices.Service("a").DependsOn("gone", required: false)));

		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync(ComposeServices.Project(ComposeServices.Service("a").DependsOn("gone"))));
	}

	[Fact]
	public async Task EachPlatformRunsOnItsEngineAndSharesTheNetwork()
	{
		ComposeService db = ComposeServices.Service("db") with
		{
			Expose = [new ComposePort(5432, "tcp")],
			Mounts = [new ComposeMount("volume", "data", "/data")],
		};

		await StartAsync(ComposeServices.Project(db, ComposeServices.Service("web", ComposePlatform.Windows)));

		Assert.Equal("wsl", _resources.Plans["db"].Runtime);
		Assert.Equal("windows", _resources.Plans["web"].Runtime);
		Assert.Equal([new ComposePort(5432, "tcp")], _resources.Plans["db"].Ports);
		Assert.Equal("p_data", Assert.Single(_resources.Plans["db"].Mounts).Source);
		Assert.Equal(["create network p_default on wsl", "create volume p_data on wsl"], _resources.Events.Take(2));
	}

	[Fact]
	public async Task ExposedPortsStayUnpublishedOnOneEngine()
	{
		ComposeService db = ComposeServices.Service("db") with { Expose = [new ComposePort(5432, "tcp")] };

		await StartAsync(ComposeServices.Project(db));

		Assert.Empty(_resources.Plans["db"].Ports);
	}

	[Fact]
	public async Task EveryLinuxServiceIsAskedForWhenTheEngineIsChosen()
	{
		List<CreateContainerParameters> asked = [];
		ComposeService db = ComposeServices.Service("db") with { Mounts = [new ComposeMount("bind", "/var/run/docker.sock", "/var/run/docker.sock")] };
		ComposeProject project = ComposeServices.Project(db, ComposeServices.Service("api"), ComposeServices.Service("web", ComposePlatform.Windows));

		ComposeDeployment deployment = new(project, _resources, services =>
		{
			asked.AddRange(services);
			return "wsl";
		});
		await using ConfiguredAsyncDisposable scope = deployment.ConfigureAwait(true);

		await deployment.StartAsync(TestContext.Current.CancellationToken);

		Assert.Equal(2, asked.Count);
		Assert.Contains(asked, static parameters => parameters.HostConfig!.Mounts!.Any(static mount => mount.Source == "/var/run/docker.sock"));
		Assert.Equal(["wsl", "wsl"], [_resources.Plans["db"].Runtime, _resources.Plans["api"].Runtime]);
	}

	[Fact]
	public async Task DisposingRemovesContainersBeforeNetworksAndVolumes()
	{
		ComposeService db = ComposeServices.Service("db") with { Mounts = [new ComposeMount("volume", "data", "/data")] };
		ComposeDeployment deployment = new(ComposeServices.Project(db), _resources, static _ => "wsl");
		await deployment.StartAsync(TestContext.Current.CancellationToken);
		_resources.Events.Clear();

		await deployment.DisposeAsync();

		Assert.Equal(["remove db", "remove p_default", "remove p_data"], _resources.Events);
	}

	[Fact]
	public async Task AScaledServiceRunsAsOftenAsAskedAndItsDependentsWaitForAll()
	{
		ComposeProject project = ComposeServices.Project(ComposeServices.Service("web").DependsOn("api"), ComposeServices.Service("api"));

		await StartAsync(project, new ComposeConfiguration(scaledServices: new Dictionary<string, ushort> { ["api"] = 2 }));

		Assert.Equal(["api-1", "api-2", "web-1"], _resources.Instances.Select(static plan => $"{plan.Service.Name}-{plan.Instance}"));
		Assert.Equal(["start api", "start api", "start web"], _resources.Events.Where(static entry => entry.StartsWith("start", StringComparison.Ordinal)));
	}

	[Fact]
	public async Task OnlyChosenServicesAndWhatTheyDependOnStart()
	{
		ComposeProject project = ComposeServices.Project(
			ComposeServices.Service("web").DependsOn("api"),
			ComposeServices.Service("api"),
			ComposeServices.Service("other"));

		await StartAsync(project, new ComposeConfiguration(services: ["web"]));

		Assert.Equal(["api", "web"], _resources.Plans.Keys.Order(StringComparer.Ordinal));
	}

	[Fact]
	public async Task AnExposedPortIsPublishedAndAwaitedOnItsInstanceOnly()
	{
		ComposeConfiguration options = new(
			scaledServices: new Dictionary<string, ushort> { ["web"] = 2 },
			exposedServices: [new ComposeExposedService("web", 2, 80)]);

		await StartAsync(ComposeServices.Project(ComposeServices.Service("web")), options);

		Assert.Empty(_resources.Instances[0].Ports);
		Assert.Equal([new ComposePort(80, "tcp")], _resources.Instances[1].Ports);
		Assert.Equal([(ushort)80], _resources.Instances[1].AwaitPorts);
	}

	[Theory]
	[InlineData("aap", 1)]
	[InlineData("web", 2)]
	public async Task AnUnknownServiceOfTheBuilderFailsBeforeAnythingIsMade(string name, int instance)
	{
		ComposeConfiguration options = new(exposedServices: [new ComposeExposedService(name, (ushort)instance, 80)]);

		ComposeServiceNotFoundException exception = await Assert.ThrowsAsync<ComposeServiceNotFoundException>(
			() => StartAsync(ComposeServices.Project(ComposeServices.Service("web")), options));

		Assert.Contains($"'{name}-{instance}'", exception.Message, StringComparison.Ordinal);
		Assert.Empty(_resources.Events);
	}

	private async Task StartAsync(ComposeProject project, ComposeConfiguration? options = null)
	{
		ComposeDeployment deployment = new(project, _resources, static _ => "wsl", options);
		await using ConfiguredAsyncDisposable scope = deployment.ConfigureAwait(true);

		await deployment.StartAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
	}

	private sealed class Resources : IComposeResources
	{
		public List<string> Events { get; } = [];

		public Dictionary<string, ComposeServicePlan> Plans { get; } = [];

		public List<ComposeServicePlan> Instances { get; } = [];

		public string? FailingService { get; set; }

		public long ExitCode { get; set; }

		public INetwork CreateNetwork(ComposeResource network, string runtime, bool windows)
		{
			Mock<INetwork> mock = new();
			mock.Setup(resource => resource.CreateAsync(It.IsAny<CancellationToken>()))
				.Callback(() => Events.Add($"create network {network.Name} on {runtime}"))
				.Returns(Task.CompletedTask);
			mock.Setup(resource => resource.DisposeAsync())
				.Callback(() => Events.Add($"remove {network.Name}"))
				.Returns(ValueTask.CompletedTask);
			return mock.Object;
		}

		public IVolume CreateVolume(ComposeResource volume, string runtime)
		{
			Mock<IVolume> mock = new();
			mock.Setup(resource => resource.CreateAsync(It.IsAny<CancellationToken>()))
				.Callback(() => Events.Add($"create volume {volume.Name} on {runtime}"))
				.Returns(Task.CompletedTask);
			mock.Setup(resource => resource.DisposeAsync())
				.Callback(() => Events.Add($"remove {volume.Name}"))
				.Returns(ValueTask.CompletedTask);
			return mock.Object;
		}

		public IContainer CreateContainer(ComposeServicePlan plan, IReadOnlyList<INetwork> networks)
		{
			string name = plan.Service.Name;
			Plans[name] = plan;
			Instances.Add(plan);

			Mock<IContainer> mock = new();
			mock.Setup(container => container.StartAsync(It.IsAny<CancellationToken>()))
				.Returns(() =>
				{
					Events.Add($"start {name}");
					return name == FailingService ? Task.FromException(new InvalidOperationException("unhealthy")) : Task.CompletedTask;
				});
			mock.SetupGet(container => container.State)
				.Returns(() => name == "init" ? TestcontainersStates.Exited : TestcontainersStates.Running);
			mock.Setup(container => container.GetExitCodeAsync(It.IsAny<CancellationToken>()))
				.ReturnsAsync(() => ExitCode);
			mock.Setup(container => container.GetLogsAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
				.ReturnsAsync(($"log of {name}", string.Empty));
			mock.Setup(container => container.DisposeAsync())
				.Callback(() => Events.Add($"remove {name}"))
				.Returns(ValueTask.CompletedTask);
			return mock.Object;
		}
	}
}
