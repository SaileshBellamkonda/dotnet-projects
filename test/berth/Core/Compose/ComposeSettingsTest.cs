#nullable enable

using System.Collections.Generic;
using System.Linq;

using GoldBull.Berth.Compose;
using GoldBull.Berth.Models;
using GoldBull.Berth.Runtimes.Wslc;
using GoldBull.Berth.Tests.Runtimes.Docker;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Berth.Tests.Compose;

public sealed class ComposeSettingsTest
{
	[Fact]
	public void TheServiceBecomesTheParametersOfItsContainer()
	{
		ComposeService service = ComposeServices.Service("db") with
		{
			Command = ["postgres"],
			Environment = new Dictionary<string, string> { ["A"] = "1" },
			Labels = new Dictionary<string, string> { ["l"] = "v" },
			User = "u",
			WorkingDirectory = "/w",
			Hostname = "h",
			AddedCapabilities = ["NET_ADMIN"],
			TemporaryFileSystems = ["/t"],
			Expose = [new ComposePort(9000, "tcp")],
		};

		CreateContainerParameters parameters = Apply(service, [new ComposePort(80, "udp", 8080, "127.0.0.1")]);

		Assert.Equal(["postgres"], parameters.Cmd);
		Assert.Null(parameters.Entrypoint);
		Assert.Equal(["A=1"], parameters.Env);
		Assert.Equal("v", parameters.Labels["l"]);
		Assert.Equal("db", parameters.Labels["com.docker.compose.service"]);
		Assert.Equal("p", parameters.Labels["com.docker.compose.project"]);
		Assert.Equal(("u", "/w", "h"), (parameters.User, parameters.WorkingDir, parameters.Hostname));
		Assert.Null(parameters.Platform);
		Assert.Equal(["NET_ADMIN"], parameters.HostConfig!.CapAdd);
		Assert.Equal(("tmpfs", "/t"), parameters.HostConfig.Mounts!.Select(static mount => (mount.Type!, mount.Target!)).Single());
		Assert.Equal(["80/udp", "9000/tcp"], parameters.ExposedPorts!.Keys.Order(StringComparer.Ordinal));
		PortBinding binding = Assert.Single(parameters.HostConfig.PortBindings!["80/udp"]);
		Assert.Equal(("127.0.0.1", "8080"), (binding.HostIP, binding.HostPort));
	}

	[Fact]
	public void AHealthCheckOfWordsBecomesAShellCommand()
	{
		ComposeService service = ComposeServices.Service("db") with
		{
			HealthCheck = new ComposeHealthCheck(false, ["CMD", "pg_isready", "-U", "it's me"], Retries: 5),
		};

		HealthcheckConfig check = Apply(service, []).Healthcheck!;

		Assert.Equal(["CMD-SHELL", "pg_isready -U 'it'\\''s me'"], check.Test);
		Assert.Equal(5, check.Retries);
	}

	[Fact]
	public void ADisabledHealthCheckIsNone()
		=> Assert.Equal(["NONE"], Apply(ComposeServices.Service("db") with { HealthCheck = new ComposeHealthCheck(true, []) }, []).Healthcheck!.Test);

	[Fact]
	public void WhatTheEnginesCannotApplyFails()
	{
		_ = Assert.Throws<NotSupportedException>(() => Apply(ComposeServices.Service("a") with { TemporaryFileSystems = ["/t:size=1m"] }, []));
		_ = Assert.Throws<NotSupportedException>(() => Apply(ComposeServices.Service("a") with { Mounts = [new ComposeMount("tmpfs", null, "/t", Size: 1)] }, []));
		_ = Assert.Throws<NotSupportedException>(() => Apply(ComposeServices.Service("a") with { Command = [] }, []));
	}

	[Theory]
	[InlineData("/var/run/docker.sock", "wsl")]
	[InlineData("C:\\data", "wslc")]
	public void OneServiceThatNeedsWslMovesEveryLinuxService(string source, string expected)
	{
		CreateContainerParameters plain = Apply(ComposeServices.Service("api"), []);
		CreateContainerParameters mounting = Apply(ComposeServices.Service("db") with { Mounts = [new ComposeMount("bind", source, "/data")] }, []);

		string runtime = ComposeSettings.SelectLinuxRuntime(
			[plain, mounting],
			new WslcRuntime(new FakeCliRunner()),
			static name => new FakeComposeRuntime(name),
			static _ => null,
			NullLogger.Instance);

		Assert.Equal(expected, runtime);
	}

	private static CreateContainerParameters Apply(ComposeService service, IReadOnlyList<ComposePort> ports)
	{
		CreateContainerParameters parameters = new();

		ComposeSettings.Apply(parameters, new ComposeServicePlan
		{
			Service = service,
			Project = "p",
			Runtime = "wsl",
			ExternalNetworks = [],
			Aliases = [service.Name],
			Mounts = service.Mounts,
			Ports = ports,
		});

		return parameters;
	}
}
