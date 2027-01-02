namespace GoldBull.ContainerRuntimes.Docker;

/// <summary>
/// Covers the arguments of <c>docker create</c>.
/// </summary>
public sealed class DockerCreateArgumentsTest
{
	/// <summary>
	/// A request with only an image creates it without pulling.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ImageAloneIsNotPulled() => Assert.Equal(["create", "--pull", "never", "alpine"], await CreateAsync(new() { Image = "alpine" }));

	/// <summary>
	/// Every setting of a request has its option.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task EverySettingIsApplied()
	{
		GoldBull.ContainerRuntimes.Models.CreateContainerParameters parameters = new()
		{
			Image = "alpine:3",
			Name = "web",
			Platform = "linux/amd64",
			Hostname = "host1",
			User = "1000:1000",
			WorkingDir = "/srv",
			Entrypoint = ["/bin/sh", "-c"],
			Cmd = ["echo $HOME"],
			Labels = new Dictionary<string, string> { ["b"] = "2", ["a"] = "x=y" },
			ExposedPorts = new Dictionary<string, GoldBull.ContainerRuntimes.Models.EmptyStruct> { ["80/tcp"] = default },
			Healthcheck = new()
			{
				Test = ["CMD-SHELL", "true"],
				Interval = TimeSpan.FromSeconds(2),
				Timeout = TimeSpan.FromMilliseconds(500),
				StartPeriod = TimeSpan.Zero,
				Retries = 3,
			},
			HostConfig = new()
			{
				AutoRemove = true,
				Privileged = true,
				CgroupnsMode = "host",
				CapAdd = ["IPC_LOCK"],
				ExtraHosts = ["db:10.0.0.1"],
				PortBindings = new Dictionary<string, IList<GoldBull.ContainerRuntimes.Models.PortBinding>>
				{
					["80/tcp"] = [new() { HostPort = string.Empty }],
					["53/udp"] = [new() { HostPort = "5353" }, new() { HostIP = "127.0.0.1" }, new() { HostIP = "::1", HostPort = "54" }],
				},
				Mounts =
				[
					new() { Type = "bind", Source = "/data/a,b", Target = "/a", ReadOnly = true },
					new() { Type = "volume", Source = "vol", Target = "/v", ReadOnly = false },
					new() { Type = "tmpfs", Source = string.Empty, Target = "/t" },
				],
			},
			NetworkingConfig = new()
			{
				EndpointsConfig = new Dictionary<string, GoldBull.ContainerRuntimes.Models.EndpointSettings>
				{
					["plain"] = new(),
					["net"] = new() { Aliases = ["db", "cache"], MacAddress = "02:42:ac:11:00:02", IPAddress = "172.20.0.5" },
				},
			},
		};

		string[] expected =
		[
			"create", "--pull", "never",
			"--name", "web",
			"--platform", "linux/amd64",
			"--hostname", "host1",
			"--user", "1000:1000",
			"--workdir", "/srv",
			"--label", "a=x=y", "--label", "b=2",
			"--expose", "80/tcp",
			"--rm", "--privileged", "--cgroupns", "host",
			"--cap-add", "IPC_LOCK",
			"--add-host", "db:10.0.0.1",
			"--publish", "80/tcp",
			"--publish", "5353:53/udp", "--publish", "127.0.0.1::53/udp", "--publish", "[::1]:54:53/udp",
			"--mount", "type=bind,\"source=/data/a,b\",target=/a,readonly",
			"--mount", "type=volume,source=vol,target=/v",
			"--mount", "type=tmpfs,target=/t",
			"--health-cmd", "true", "--health-interval", "2000000000ns", "--health-timeout", "500000000ns", "--health-retries", "3",
			"--network", "plain",
			"--network", "name=net,alias=db,alias=cache,mac-address=02:42:ac:11:00:02,ip=172.20.0.5",
			"--entrypoint", "/bin/sh",
			"alpine:3", "-c", "echo $HOME",
		];

		Assert.Equal(expected, await CreateAsync(parameters));
	}

	/// <summary>
	/// Environment values reach the command through a file or its own environment, never through the arguments.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task EnvironmentValuesStayOutOfTheArguments()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("id\n"));

		string id = await new DockerRuntime(runner).Containers.CreateAsync(new() { Image = "alpine", Env = ["TOKEN=secret", "KEY=line1\nline2"] }, TestContext.Current.CancellationToken);

		CliCommand command = Assert.Single(runner.Commands);
		Assert.Equal("id", id);
		Assert.Equal("docker", command.FileName);
		Assert.DoesNotContain(command.Arguments, argument => argument.Contains("secret", StringComparison.Ordinal) || argument.Contains("line1", StringComparison.Ordinal));
		Assert.Equal("TOKEN=secret\n", Assert.Single(runner.EnvironmentFiles));
		Assert.Equal("KEY", command.Arguments[command.Arguments.ToList().IndexOf("--env") + 1]);
		Assert.Equal("line1\nline2", command.Environment!["KEY"]);
		Assert.False(System.IO.File.Exists(command.Arguments[command.Arguments.ToList().IndexOf("--env-file") + 1]));
	}

	/// <summary>
	/// A health check can switch the one of the image off.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task DisabledHealthCheckIsPassedOn()
	{
		IReadOnlyList<string> arguments = await CreateAsync(new() { Image = "alpine", Healthcheck = new() { Test = ["NONE"], Retries = 3 } });

		Assert.Equal(["create", "--pull", "never", "--no-healthcheck", "alpine"], arguments);
	}

	/// <summary>
	/// A setting the command cannot express throws and starts nothing.
	/// </summary>
	/// <param name="setting">The setting.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("Healthcheck.Test")]
	[InlineData("NetworkingConfig.EndpointsConfig.Gateway")]
	[InlineData("HostConfig.Mounts.Type")]
	public async Task InexpressibleSettingThrows(string setting)
	{
		GoldBull.ContainerRuntimes.Models.CreateContainerParameters parameters = new() { Image = "alpine" };

		switch (setting)
		{
			case "Healthcheck.Test":
				parameters.Healthcheck = new() { Test = ["CMD", "curl", "localhost"] };
				break;
			case "NetworkingConfig.EndpointsConfig.Gateway":
				parameters.NetworkingConfig.EndpointsConfig = new Dictionary<string, GoldBull.ContainerRuntimes.Models.EndpointSettings> { ["n"] = new() { Gateway = "10.0.0.1" } };
				break;
			default:
				parameters.HostConfig.Mounts = [new() { Type = "cluster", Target = "/c" }];
				break;
		}

		FakeCliRunner runner = new();
		DockerRuntime runtime = new(runner);

		RuntimeSettingNotSupportedException exception = await Assert.ThrowsAsync<RuntimeSettingNotSupportedException>(
			() => runtime.Containers.CreateAsync(parameters, TestContext.Current.CancellationToken));

		Assert.Equal(setting, exception.Setting.Name);
		Assert.Equal(setting, Assert.Single(runtime.GetRejectedSettings(parameters)).Name);
		Assert.Empty(runner.Commands);
	}

	/// <summary>
	/// The PID namespace and the binds in the form of the engine are passed as the command takes them.
	/// </summary>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	[Fact]
	public async Task PidModeAndBindsAreApplied()
	{
		IReadOnlyList<string> arguments = await CreateAsync(new GoldBull.ContainerRuntimes.Models.CreateContainerParameters
		{
			Image = "alpine",
			HostConfig = new GoldBull.ContainerRuntimes.Models.HostConfig { PidMode = "host", Binds = ["/run/netns:/run/netns", "data:/data:ro"] },
		})
			.ConfigureAwait(true);

		Assert.Equal(["create", "--pull", "never", "--pid", "host", "--volume", "/run/netns:/run/netns", "--volume", "data:/data:ro", "alpine"], arguments);
	}

	/// <summary>
	/// A new property of a model has to be applied or rejected here before this list takes it.
	/// </summary>
	/// <param name="model">The model.</param>
	/// <param name="properties">The properties the arguments are built from.</param>
	[Theory]
	[InlineData(typeof(GoldBull.ContainerRuntimes.Models.CreateContainerParameters), "Cmd Entrypoint Env ExposedPorts Healthcheck HostConfig Hostname Image Labels Name NetworkingConfig Platform User WorkingDir")]
	[InlineData(typeof(GoldBull.ContainerRuntimes.Models.HostConfig), "AutoRemove Binds CapAdd CapDrop CgroupnsMode ExtraHosts LogConfig Memory MemorySwap Mounts NanoCPUs PidMode PidsLimit PortBindings Privileged SecurityOpt")]
	[InlineData(typeof(GoldBull.ContainerRuntimes.Models.NetworkingConfig), "EndpointsConfig")]
	[InlineData(typeof(GoldBull.ContainerRuntimes.Models.EndpointSettings), "Aliases Gateway IPAddress MacAddress")]
	[InlineData(typeof(GoldBull.ContainerRuntimes.Models.PortBinding), "HostIP HostPort")]
	[InlineData(typeof(GoldBull.ContainerRuntimes.Models.Mount), "ReadOnly Source Target Type")]
	[InlineData(typeof(GoldBull.ContainerRuntimes.Models.HealthcheckConfig), "Interval Retries StartPeriod Test Timeout")]
	[InlineData(typeof(GoldBull.ContainerRuntimes.Models.LogConfig), "Config Type")]
	public void EveryModelPropertyIsKnown(Type model, string properties)
	{
		ArgumentNullException.ThrowIfNull(model);
		ArgumentNullException.ThrowIfNull(properties);

		Assert.Equal(properties.Split(' '), model.GetProperties().Select(property => property.Name).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// The settings that restrict a container have their options, after the engine was asked for its system.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task RestrictionsAreApplied()
	{
		FakeCliRunner runner = new(Engine("linux"), FakeCliRunner.Success("id\n"));

		_ = await new DockerRuntime(runner).Containers.CreateAsync(Restricted(), TestContext.Current.CancellationToken);

		Assert.Equal(
			[
				"create", "--pull", "never", "--cap-drop", "ALL", "--security-opt", "no-new-privileges", "--memory", "1024", "--memory-swap", "2048",
				"--cpus", "1.5", "--pids-limit", "7", "--log-driver", "json-file", "--log-opt", "max-file=2", "--log-opt", "max-size=10", "alpine",
			],
			runner.Commands[^1].Arguments);
	}

	/// <summary>
	/// A Windows engine gets no container that it cannot restrict.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task WindowsEngineRefusesRestrictions()
	{
		FakeCliRunner runner = new(Engine("windows"));

		RuntimeSettingNotSupportedException failure = await Assert.ThrowsAsync<RuntimeSettingNotSupportedException>(
			() => new DockerRuntime(runner).Containers.CreateAsync(Restricted(), TestContext.Current.CancellationToken));

		Assert.Equal("HostConfig.CapDrop", failure.Setting.Name);
		Assert.Single(runner.Commands);
	}

	/// <summary>
	/// A container that the engine created without one of its limits is removed, and the creation fails.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task DiscardedLimitFailsTheCreation()
	{
		CliResult created = new(0, Encoding.UTF8.GetBytes("id\n"), Encoding.UTF8.GetBytes("WARNING: PIDs limit discarded.\n"));
		FakeCliRunner runner = new(Engine("linux"), created, FakeCliRunner.Success(string.Empty));

		RuntimeSettingNotSupportedException failure = await Assert.ThrowsAsync<RuntimeSettingNotSupportedException>(
			() => new DockerRuntime(runner).Containers.CreateAsync(Restricted(), TestContext.Current.CancellationToken));

		Assert.Equal("HostConfig.PidsLimit", failure.Setting.Name);
		Assert.Equal(["rm", "--force", "--volumes", "id"], runner.Commands[^1].Arguments);
	}

	/// <summary>
	/// The removal of such a container has a time limit, and its failure leaves the refusal of the setting.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task RemovalAfterADiscardedLimitIsBounded()
	{
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		DiscardingRunner runner = new(caller);

		RuntimeSettingNotSupportedException failure = await Assert.ThrowsAsync<RuntimeSettingNotSupportedException>(
			() => new DockerRuntime(runner).Containers.CreateAsync(Restricted(), caller.Token));

		Assert.Equal("HostConfig.PidsLimit", failure.Setting.Name);
		Assert.True(runner.RemovalCanBeCancelled);
		Assert.False(runner.RemovalFollowsTheCaller);
	}

	private static CliResult Engine(string os) => FakeCliRunner.Success($"{{\"Server\":{{\"Os\":\"{os}\"}}}}\n");

	private static GoldBull.ContainerRuntimes.Models.CreateContainerParameters Restricted()
		=> new()
		{
			Image = "alpine",
			HostConfig = new()
			{
				CapDrop = ["ALL"],
				SecurityOpt = ["no-new-privileges"],
				Memory = 1024,
				MemorySwap = 2048,
				NanoCPUs = 1_500_000_000,
				PidsLimit = 7,
				LogConfig = new() { Type = "json-file", Config = new Dictionary<string, string> { ["max-size"] = "10", ["max-file"] = "2" } },
			},
		};

	// Creates without the limit, and fails the removal; the caller gives up while the removal runs.
	private sealed class DiscardingRunner(CancellationTokenSource caller) : ICliRunner
	{
		public bool RemovalCanBeCancelled { get; private set; }

		public bool RemovalFollowsTheCaller { get; private set; }

		[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1849", Justification = "The token has to be cancelled before the next line reads it.")]
		public Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
		{
			switch (command.Arguments[0])
			{
				case "version":
					standardOutput.Write(Engine("linux").Output.Span);
					return Task.FromResult(0);
				case "create":
					standardOutput.Write("id\n"u8);
					standardError.Write("WARNING: PIDs limit discarded.\n"u8);
					return Task.FromResult(0);
				default:
					caller.Cancel();
					RemovalCanBeCancelled = cancellationToken.CanBeCanceled;
					RemovalFollowsTheCaller = cancellationToken.IsCancellationRequested;
					standardError.Write("Error response from daemon: busy\n"u8);
					return Task.FromResult(1);
			}
		}
	}

	private static async Task<IReadOnlyList<string>> CreateAsync(GoldBull.ContainerRuntimes.Models.CreateContainerParameters parameters)
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("id\n"));

		_ = await new DockerRuntime(runner).Containers.CreateAsync(parameters, TestContext.Current.CancellationToken)
			.ConfigureAwait(false);

		return Assert.Single(runner.Commands).Arguments;
	}
}
