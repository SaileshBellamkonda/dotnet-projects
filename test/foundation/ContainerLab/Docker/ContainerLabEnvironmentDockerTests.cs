// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerLab.Fixtures;

namespace GoldBull.ContainerLab.Docker;

/// <summary>
/// End-to-end tests of <see cref="ContainerLabEnvironment"/> against the real, pinned <c>ghcr.io/srl-labs/clab</c>
/// image and a real Docker daemon. Gated by <see cref="ContainerLabFixture"/>, which detects the Docker engine instead of reading an environment variable: the tests skip with a reason
/// when no engine answers, and fail when one answers but the helper container or a lab cannot be started.
/// </summary>
[Trait("Category", "Docker")]
[Collection(ContainerLabDockerCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class ContainerLabEnvironmentDockerTests(ContainerLabFixture fixture) : IClassFixture<ContainerLabFixture>
{
	/// <summary>
	/// Deploys a two-node <c>linux</c>-kind alpine lab and verifies both nodes are reported by a confirming inspect — the library's own smoke test of the
	/// full validate/deploy/inspect/destroy lifecycle against the real pinned image.
	/// </summary>
	[Fact]
	public async Task DeployAsync_TwoNodeAlpineLab_BothNodesAreReportedByInspect()
	{
		await fixture.RequireAsync();

		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("clab-smoke")
			.AddNode("n1", kind: "linux", image: "alpine:latest")
			.AddNode("n2", kind: "linux", image: "alpine:latest")
			.AddLink("n1:eth1", "n2:eth1")
			.Build();

		await using DeployedContainerLab lab = await ContainerLabFixture.DeployAsync(topology, TestContext.Current.CancellationToken);

		// ContainerLabNodeStatus.Name is the full "<prefix>-<lab>-<node>" container name, confirmed from a real
		// captured sample (see that property's own remarks) — not the bare topology node name.
		ContainerLabInspectResult inspect = await lab.InspectAsync(TestContext.Current.CancellationToken);
		Assert.Contains(inspect.Nodes, node => node.Name.EndsWith("-n1", StringComparison.Ordinal));
		Assert.Contains(inspect.Nodes, node => node.Name.EndsWith("-n2", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a topology <c>containerlab validate</c> itself rejects (no nodes) surfaces as a non-retriable
	/// <see cref="ContainerLabErrorCodes.INVALID_TOPOLOGY"/>-coded <see cref="ContainerLabException"/>, confirmed against
	/// the real pinned binary rather than only this library's own pre-emission checks.
	/// </summary>
	/// <remarks>
	/// A <see cref="ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE"/>-coded exception (the helper container could not be started on an engine that answers) is not skipped: it fails
	/// this test through the assertion on the code, like any other engine-reachable failure.
	/// </remarks>
	[Fact]
	public async Task ValidateAsync_TopologyWithNoNodes_ThrowsInvalidTopology()
	{
		await fixture.RequireAsync();

		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("clab-invalid").Build();

		ContainerLabException exception = await Assert.ThrowsAsync<ContainerLabException>(
			() => ContainerLabEnvironment.ValidateAsync(topology, cancellationToken: TestContext.Current.CancellationToken));

		Assert.Equal(ContainerLabErrorCodes.INVALID_TOPOLOGY, exception.Code);
	}
}
