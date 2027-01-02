namespace GoldBull.ContainerRuntimes.Wslc;

/// <summary>
/// Covers the arguments of <c>wslc create</c> and the settings it cannot express.
/// </summary>
public sealed class WslcCreateArgumentsTest
{
	/// <summary>
	/// Every setting that applies becomes an option, and the environment stays off the command line.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task CreateBuildsTheArguments()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("id\r\n"));
		Models.CreateContainerParameters parameters = new()
		{
			Image = "alpine",
			Name = "n",
			Hostname = "h",
			User = "u",
			WorkingDir = "/w",
			Entrypoint = ["sh", "-c"],
			Cmd = ["true"],
			Env = ["A=secret", "M=line1\nline2"],
			ExposedPorts = new Dictionary<string, Models.EmptyStruct> { ["80/tcp"] = default },
			Healthcheck = new Models.HealthcheckConfig { Test = ["CMD-SHELL", "true"], Interval = TimeSpan.FromSeconds(1), Retries = 3 },
			HostConfig = new Models.HostConfig
			{
				AutoRemove = true,
				CapAdd = ["NET_ADMIN"],
				PortBindings = new Dictionary<string, IList<Models.PortBinding>> { ["80/tcp"] = [new Models.PortBinding()] },
				Mounts = [new Models.Mount { Type = "bind", Source = "C:\\a b", Target = "/data", ReadOnly = true }],
			},
			NetworkingConfig = new Models.NetworkingConfig
			{
				EndpointsConfig = new Dictionary<string, Models.EndpointSettings> { ["net1"] = new() { Aliases = ["db", "web"], IPAddress = "172.18.0.5" } },
			},
		};
		parameters.Labels["k"] = "v";

		string id = await new WslcRuntime(runner).Containers.CreateAsync(parameters, TestContext.Current.CancellationToken);

		CliCommand command = Assert.Single(runner.Commands);
		List<string> arguments = [.. command.Arguments];
		int file = arguments.IndexOf("--env-file") + 1;
		arguments[file] = "<file>";

		Assert.Equal("id", id);
		Assert.Equal(
			[
				"create", "--pull", "never", "--name", "n", "--hostname", "h", "--user", "u", "--workdir", "/w", "--label", "k=v",
				"--env-file", "<file>", "--env", "M",
				"--rm", "--label", "gb.berth.auto-remove=true", "--cap-add", "NET_ADMIN", "--publish", "80/tcp",
				"--mount", "type=bind,source=C:\\a b,target=/data,readonly",
				"--health-cmd", "true", "--health-interval", "1000000000ns", "--health-retries", "3",
				"--network", "name=net1,alias=db,alias=web", "--ip", "172.18.0.5",
				"--entrypoint", "sh", "alpine", "-c", "true",
			],
			arguments);
		Assert.Equal("A=secret\n", Assert.Single(runner.EnvironmentFiles));
		Assert.Equal("line1\nline2", command.Environment!["M"]);
	}

	/// <summary>
	/// What only Docker on another runtime has is rejected and marked so.
	/// </summary>
	/// <param name="setting">The name of the setting.</param>
	[Theory]
	[InlineData("Platform")]
	[InlineData("HostConfig.Privileged")]
	[InlineData("HostConfig.ExtraHosts")]
	[InlineData("HostConfig.CgroupnsMode")]
	[InlineData("HostConfig.CapDrop")]
	[InlineData("HostConfig.SecurityOpt")]
	[InlineData("HostConfig.Memory")]
	[InlineData("HostConfig.MemorySwap")]
	[InlineData("HostConfig.NanoCPUs")]
	[InlineData("HostConfig.PidsLimit")]
	[InlineData("HostConfig.LogConfig")]
	[InlineData("HostConfig.Mounts.Source")]
	[InlineData("NetworkingConfig.EndpointsConfig.MacAddress")]
	[InlineData("NetworkingConfig.EndpointsConfig.IPAddress")]
	public void SettingsOfAnotherRuntimeAreRejected(string setting)
	{
		SettingRejection rejection = Assert.Single(new WslcRuntime(new FakeCliRunner()).GetRejectedSettings(Request(setting)));

		Assert.Equal(new SettingRejection(setting, SupportedByAnotherRuntime: true), rejection);
	}

	/// <summary>
	/// What no command line has is rejected as such.
	/// </summary>
	/// <param name="setting">The name of the setting.</param>
	[Theory]
	[InlineData("Healthcheck.Test")]
	[InlineData("HostConfig.Mounts.Type")]
	[InlineData("NetworkingConfig.EndpointsConfig.Gateway")]
	public void SettingsOfNoRuntimeAreRejected(string setting)
	{
		SettingRejection rejection = Assert.Single(new WslcRuntime(new FakeCliRunner()).GetRejectedSettings(Request(setting)));

		Assert.Equal(new SettingRejection(setting, SupportedByAnotherRuntime: false), rejection);
	}

	/// <summary>
	/// A request with a rejected setting starts no command.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task CreateThrowsForARejectedSetting()
	{
		FakeCliRunner runner = new();
		IRuntimeContainerOperations containers = new WslcRuntime(runner).Containers;

		await Assert.ThrowsAsync<RuntimeSettingNotSupportedException>(() => containers.CreateAsync(Request("HostConfig.Privileged"), TestContext.Current.CancellationToken));

		Assert.Empty(runner.Commands);
	}

	/// <summary>
	/// Only Windows paths are bind sources: for a Linux path <c>wslc</c> would create a folder on the host.
	/// </summary>
	/// <param name="source">The bind source.</param>
	/// <param name="accepted">Whether it is accepted.</param>
	[Theory]
	[InlineData(@"C:\data", true)]
	[InlineData("d:/data", true)]
	[InlineData(@"\\server\share", true)]
	[InlineData("/var/run/docker.sock", false)]
	[InlineData("//./pipe/docker_engine", false)]
	[InlineData(@"\\.\pipe\docker_engine", false)]
	[InlineData("data", false)]
	[InlineData("C:data", false)]
	public void BindSourceMustBeAWindowsPath(string source, bool accepted)
	{
		WslcRuntime runtime = new(new FakeCliRunner());

		if (accepted)
		{
			Assert.Equal(source, runtime.ToBindSource(source));
		}
		else
		{
			Assert.Throws<RuntimeSettingNotSupportedException>(() => runtime.ToBindSource(source));
		}
	}

	private static Models.CreateContainerParameters Request(string setting)
	{
		Models.CreateContainerParameters parameters = new() { Image = "alpine" };
		Models.EndpointSettings endpoint = new();
		parameters.NetworkingConfig.EndpointsConfig = new Dictionary<string, Models.EndpointSettings> { ["net1"] = endpoint };

		switch (setting)
		{
			case "HostConfig.CapDrop":
				parameters.HostConfig.CapDrop = ["ALL"];
				break;
			case "HostConfig.SecurityOpt":
				parameters.HostConfig.SecurityOpt = ["no-new-privileges"];
				break;
			case "HostConfig.Memory":
				parameters.HostConfig.Memory = 1;
				break;
			case "HostConfig.MemorySwap":
				parameters.HostConfig.MemorySwap = 1;
				break;
			case "HostConfig.NanoCPUs":
				parameters.HostConfig.NanoCPUs = 1;
				break;
			case "HostConfig.PidsLimit":
				parameters.HostConfig.PidsLimit = 1;
				break;
			case "HostConfig.LogConfig":
				parameters.HostConfig.LogConfig = new();
				break;
			case "Platform":
				parameters.Platform = "linux/arm64";
				break;
			case "HostConfig.Privileged":
				parameters.HostConfig.Privileged = true;
				break;
			case "HostConfig.ExtraHosts":
				parameters.HostConfig.ExtraHosts = ["a:1.2.3.4"];
				break;
			case "HostConfig.CgroupnsMode":
				parameters.HostConfig.CgroupnsMode = "host";
				break;
			case "HostConfig.Mounts.Source":
				parameters.HostConfig.Mounts = [new Models.Mount { Type = "bind", Source = "/var/run/docker.sock", Target = "/s" }];
				break;
			case "HostConfig.Mounts.Type":
				parameters.HostConfig.Mounts = [new Models.Mount { Type = "npipe", Source = "p", Target = "/s" }];
				break;
			case "NetworkingConfig.EndpointsConfig.MacAddress":
				endpoint.MacAddress = "02:42:ac:11:00:02";
				break;
			case "NetworkingConfig.EndpointsConfig.IPAddress":
				endpoint.IPAddress = "172.18.0.5";
				parameters.NetworkingConfig.EndpointsConfig["net2"] = new Models.EndpointSettings();
				break;
			case "NetworkingConfig.EndpointsConfig.Gateway":
				endpoint.Gateway = "172.18.0.1";
				break;
			default:
				parameters.Healthcheck = new Models.HealthcheckConfig { Test = ["CMD", "true"] };
				break;
		}

		return parameters;
	}
}
