// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerRuntimes;
using GoldBull.ContainerRuntimes.Docker;

namespace GoldBull.ContainerLab.Runner;

/// <summary>Tests of how <see cref="ContainerLabRuntime"/> chooses the runtime and the host of the published ports, without an engine.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabRuntimeTests
{
	/// <summary>Verifies that only a Windows host with a set <c>DOCKER_HOST</c> and no named runtime asks for the <c>docker</c> runtime.</summary>
	/// <param name="isWindows">Whether the host is Windows.</param>
	/// <param name="runtime">The value of <c>GB_BERTH_RUNTIME</c>.</param>
	/// <param name="dockerHost">The value of <c>DOCKER_HOST</c>.</param>
	/// <param name="expected">The name asked for.</param>
	[Theory]
	[InlineData(true, null, "tcp://engine:2375", "docker")]
	[InlineData(true, "wsl", "tcp://engine:2375", null)]
	[InlineData(true, null, null, null)]
	[InlineData(false, null, "tcp://engine:2375", null)]
	public void GetPreferredName_ReturnsDocker_OnlyForAnEngineNamedOnWindows(bool isWindows, string? runtime, string? dockerHost, string? expected)
	{
		string? name = ContainerLabRuntime.GetPreferredName(isWindows, variable => variable == "DOCKER_HOST" ? dockerHost : runtime);

		Assert.Equal(expected, name);
	}

	/// <summary>Verifies that <c>TESTCONTAINERS_HOST_OVERRIDE</c> wins over the published-port host of the runtime.</summary>
	/// <param name="overridden">The value of the variable.</param>
	/// <param name="expected">The host.</param>
	[Theory]
	[InlineData(" 10.1.2.3 ", "10.1.2.3")]
	[InlineData(null, "engine")]
	public void ResolveHostname_PrefersTheOverride(string? overridden, string expected)
	{
		DockerRuntime runtime = new(new Dictionary<string, string> { ["DOCKER_HOST"] = "tcp://engine:2375" });

		Assert.Equal(expected, ContainerLabRuntime.ResolveHostname(runtime, _ => overridden));
	}

	/// <summary>Verifies which runtimes can run a lab.</summary>
	/// <param name="name">The runtime.</param>
	/// <param name="expected">Whether it can.</param>
	[Theory]
	[InlineData("docker", true)]
	[InlineData("nerdctl", false)]
	public void RequiredCapabilities_AreHeldByRuntimesWithTheEngineSocket(string name, bool expected)
	{
		IContainerRuntime runtime = ContainerRuntime.Create(name);

		Assert.Equal(expected, (runtime.Capabilities & ContainerLabRuntime.REQUIRED_CAPABILITIES) == ContainerLabRuntime.REQUIRED_CAPABILITIES);
	}
}
