// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerLab.Fixtures;

namespace GoldBull.ContainerLab.Docker;

/// <summary>
/// End-to-end tests of <see cref="DeployedContainerLab.ExecAsync"/> against the real, pinned
/// <c>ghcr.io/srl-labs/clab</c> image and a real Docker daemon. Gated by <see cref="ContainerLabFixture"/>, which detects the Docker engine (these tests skip with a reason
/// when none answers, and fail when one answers but a lab cannot be deployed), exactly like <see cref="ContainerLabEnvironmentDockerTests"/>.
/// </summary>
/// <remarks>
/// Asserts the confirmed contract captured directly against the pinned image (see <see cref="Exec.ContainerLabExecCommandResult"/>'s
/// own remarks for the raw sample): a successful command's own stdout/exit code round-trip, a command that fails
/// inside the node surfaces its own non-zero exit code without this library throwing, and a node that cannot be
/// found surfaces as a <see cref="Exceptions.ContainerLabErrorCodes.COMMAND_FAILED"/>-coded exception.
/// </remarks>
[Trait("Category", "Docker")]
[Collection(ContainerLabDockerCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeployedContainerLabExecDockerTests(ContainerLabFixture fixture) : IClassFixture<ContainerLabFixture>
{
	/// <summary>Runs a trivial, successful command and verifies its own stdout and exit code round-trip.</summary>
	[Fact]
	public async Task ExecAsync_EchoInAlpineNode_ReturnsCommandStdoutAndExitCode()
	{
		await fixture.RequireAsync();

		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("clab-exec-smoke")
			.AddNode("n1", kind: "linux", image: "alpine:latest")
			.Build();

		await using DeployedContainerLab lab = await ContainerLabFixture.DeployAsync(topology, TestContext.Current.CancellationToken);

		Exec.ContainerLabExecResult result = await lab.ExecAsync("n1", "echo hello", TestContext.Current.CancellationToken);

		Assert.Equal("hello\n", result.Stdout);
		Assert.Equal(0, result.ExitCode);
	}

	/// <summary>Runs a command that fails inside the node and verifies its own non-zero exit code is returned, not thrown.</summary>
	[Fact]
	public async Task ExecAsync_CommandThatFailsInsideNode_ReturnsNonZeroExitCodeWithoutThrowing()
	{
		await fixture.RequireAsync();

		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("clab-exec-fail-smoke")
			.AddNode("n1", kind: "linux", image: "alpine:latest")
			.Build();

		await using DeployedContainerLab lab = await ContainerLabFixture.DeployAsync(topology, TestContext.Current.CancellationToken);

		Exec.ContainerLabExecResult result = await lab.ExecAsync("n1", "ls /nonexistent", TestContext.Current.CancellationToken);

		Assert.Equal(1, result.ExitCode);
		Assert.NotEqual(string.Empty, result.Stderr);
	}

	/// <summary>Targets a node that does not exist and verifies the exec mechanism's own failure surfaces as a <c>COMMAND_FAILED</c> exception.</summary>
	[Fact]
	public async Task ExecAsync_BogusNodeName_ThrowsCommandFailed()
	{
		await fixture.RequireAsync();

		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("clab-exec-bogus-smoke")
			.AddNode("n1", kind: "linux", image: "alpine:latest")
			.Build();

		await using DeployedContainerLab lab = await ContainerLabFixture.DeployAsync(topology, TestContext.Current.CancellationToken);

		ContainerLabException exception = await Assert.ThrowsAsync<ContainerLabException>(
			() => lab.ExecAsync("doesnotexist", "echo hi", TestContext.Current.CancellationToken));

		Assert.Equal(ContainerLabErrorCodes.COMMAND_FAILED, exception.Code);
	}
}
