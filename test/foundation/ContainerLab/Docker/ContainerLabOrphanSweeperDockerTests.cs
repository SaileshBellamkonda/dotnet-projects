// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.ContainerLab.Fixtures;
using GoldBull.ContainerLab.Runner;
using GoldBull.ContainerRuntimes;
using GoldBull.ContainerRuntimes.Models;

namespace GoldBull.ContainerLab.Docker;

/// <summary>
/// End-to-end tests of <see cref="ContainerLabOrphanSweeper.SweepOrphansAsync(CancellationToken)"/> against the real, pinned
/// <c>ghcr.io/srl-labs/clab</c> image and a real Docker daemon. Gated by <see cref="ContainerLabFixture"/>, which detects the Docker engine
/// (the tests skip with a reason when none answers, and fail when one answers but a lab cannot be deployed), exactly like the sibling Docker test classes.
/// </summary>
/// <remarks>
/// Runs in the same non-parallelized <see cref="ContainerLabDockerCollectionDefinition"/> collection as every other Docker-gated test class in this
/// project. The sweeper removes only labs whose helper container is gone, so it can no longer tear down a lab another test is using; the collection
/// stays serial to avoid the documented mount race between parallel deploys on one daemon.
/// </remarks>
[Trait("Category", "Docker")]
[Collection(ContainerLabDockerCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabOrphanSweeperDockerTests(ContainerLabFixture fixture) : IClassFixture<ContainerLabFixture>
{
	/// <summary>
	/// Deploys two live labs, A and B, then removes B's helper container through the container runtime (so that the
	/// node containers and the management network stay without one), and verifies
	/// <see cref="ContainerLabOrphanSweeper.SweepOrphansAsync(CancellationToken)"/> removes B's containers and default management network and leaves A — whose helper is still
	/// alive — completely untouched.
	/// </summary>
	[Fact]
	public async Task SweepOrphansAsync_WithALiveLabAndALabWhoseHelperIsGone_RemovesOnlyTheOrphanedLab()
	{
		await fixture.RequireAsync();

		ContainerLabTopology liveTopology = ContainerLabTopologyBuilder.Create("clab-sweep-live")
			.AddNode("n1", kind: "linux", image: "alpine:latest")
			.Build();
		ContainerLabTopology orphanTopology = ContainerLabTopologyBuilder.Create("clab-sweep-orphan")
			.AddNode("n1", kind: "linux", image: "alpine:latest")
			.Build();

		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab liveLab = await ContainerLabFixture.DeployAsync(liveTopology, cancellationToken);
		DeployedContainerLab orphanLab = await ContainerLabFixture.DeployAsync(orphanTopology, cancellationToken);
		try
		{
			IContainerRuntime runtime = await ContainerLabRuntime.GetAsync(cancellationToken);

			// Every container of a lab carries the ownership label: the helper (alone, with no run-id label) and the node containers (both labels).
			IReadOnlyList<ContainerListResponse> liveBefore = await ListLabContainersAsync(runtime, liveLab.ResolvedLabName, cancellationToken);
			IReadOnlyList<ContainerListResponse> orphanBefore = await ListLabContainersAsync(runtime, orphanLab.ResolvedLabName, cancellationToken);
			ContainerListResponse orphanHelper = Assert.Single(orphanBefore, container => container.Labels?.ContainsKey(ContainerLabEnvironment.RUN_ID_LABEL_KEY) != true);
			List<ContainerListResponse> orphanNodes = [.. orphanBefore.Where(container => container.ID != orphanHelper.ID)];
			Assert.NotEmpty(orphanNodes);
			Assert.Contains(liveBefore, container => container.Labels?.ContainsKey(ContainerLabEnvironment.RUN_ID_LABEL_KEY) != true);

			IReadOnlyList<NetworkResponse> networksBefore = await runtime.Networks.ListAsync(filters: null, cancellationToken);
			NetworkResponse liveNetwork = Assert.Single(networksBefore, network => string.Equals(network.Name, $"clab-mgmt-{liveLab.ResolvedLabName[^8..]}", StringComparison.Ordinal));
			NetworkResponse orphanNetwork = Assert.Single(networksBefore, network => string.Equals(network.Name, $"clab-mgmt-{orphanLab.ResolvedLabName[^8..]}", StringComparison.Ordinal));

			// Remove B's helper: the node containers and the network are left behind.
			await runtime.Containers.RemoveAsync(orphanHelper.ID!, cancellationToken);

			ContainerLabOrphanSweepResult result = await ContainerLabOrphanSweeper.SweepOrphansAsync(cancellationToken);

			// B's leftovers are gone.
			foreach (ContainerListResponse node in orphanNodes)
			{
				Assert.Contains(node.ID, result.RemovedContainerIds);
			}

			Assert.Contains(orphanNetwork.ID, result.RemovedNetworkIds);
			Assert.Empty(await ListLabContainersAsync(runtime, orphanLab.ResolvedLabName, cancellationToken));
			Assert.DoesNotContain(await runtime.Networks.ListAsync(filters: null, cancellationToken), network => network.ID == orphanNetwork.ID);

			// A, whose helper is alive, is untouched: nothing of it was removed, its containers are all still there and running, and so is its network.
			foreach (ContainerListResponse container in liveBefore)
			{
				Assert.DoesNotContain(container.ID, result.RemovedContainerIds);
			}

			Assert.DoesNotContain(liveNetwork.ID, result.RemovedNetworkIds);
			IReadOnlyList<ContainerListResponse> liveAfter = await ListLabContainersAsync(runtime, liveLab.ResolvedLabName, cancellationToken);
			Assert.Equal(liveBefore.Select(container => container.ID).Order(StringComparer.Ordinal), liveAfter.Select(container => container.ID).Order(StringComparer.Ordinal));
			Assert.All(liveAfter, container => Assert.Equal("running", container.State));
			Assert.Contains(await runtime.Networks.ListAsync(filters: null, cancellationToken), network => network.ID == liveNetwork.ID);
		}
		finally
		{
			// Defensive cleanup only, and it must never mask an assertion failure above: A is disposed normally, B's resources are already gone by design of this test
			// (its helper was removed and the sweep removed the rest), so its disposal is expected to find nothing left to do.
			await DisposeBestEffortAsync(liveLab);
			await DisposeBestEffortAsync(orphanLab);
		}
	}

	/// <summary>
	/// Verifies that a helper that still runs is removed once the process that its owner label names has ended, and that a
	/// helper of this process is left alone.
	/// </summary>
	[Fact]
	public async Task SweepOrphansAsync_WithARunningHelperOfAnEndedProcess_RemovesItAndKeepsOurs()
	{
		await fixture.RequireAsync();

		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using Process ended = Process.Start(OperatingSystem.IsWindows() ? new ProcessStartInfo("cmd", "/c exit") : new ProcessStartInfo("true"))!;
		string endedOwner = string.Create(CultureInfo.InvariantCulture, $"{ContainerLabOwner.Machine};{ended.Id};{ended.StartTime.ToUniversalTime().Ticks}");
		await ended.WaitForExitAsync(cancellationToken);

		IContainerRuntime runtime = await ContainerLabRuntime.GetAsync(cancellationToken);
		string suffix = Guid.NewGuid().ToString("N")[..8];
		string abandoned = await StartHelperAsync(runtime, $"clab-sweep-abandoned-{suffix}", endedOwner, cancellationToken);
		string ours = await StartHelperAsync(runtime, $"clab-sweep-ours-{suffix}", ContainerLabOwner.Current, cancellationToken);
		try
		{
			ContainerLabOrphanSweepResult result = await ContainerLabOrphanSweeper.SweepOrphansAsync(cancellationToken);

			Assert.Contains(abandoned, result.RemovedContainerIds);
			Assert.DoesNotContain(ours, result.RemovedContainerIds);
		}
		finally
		{
			foreach (string id in new[] { abandoned, ours })
			{
				try
				{
					await runtime.Containers.RemoveAsync(id, CancellationToken.None);
				}
				catch (DockerContainerNotFoundException)
				{
					// The sweep removed it.
				}
			}
		}
	}

	private static async Task<string> StartHelperAsync(IContainerRuntime runtime, string labName, string owner, CancellationToken cancellationToken)
	{
		string id = await runtime.Containers.CreateAsync(
			new CreateContainerParameters
			{
				Image = ContainerLabHostOptions.DEFAULT_IMAGE_TAG,
				Entrypoint = ["sleep"],
				Cmd = ["infinity"],
				Labels = new Dictionary<string, string> { [ContainerLabEnvironment.OWNERSHIP_LABEL_KEY] = labName, [ContainerLabEnvironment.OWNER_LABEL_KEY] = owner },
			},
			cancellationToken);
		await runtime.Containers.StartAsync(id, cancellationToken);

		return id;
	}

	private static Task<IReadOnlyList<ContainerListResponse>> ListLabContainersAsync(IContainerRuntime runtime, string resolvedLabName, CancellationToken cancellationToken) =>
		runtime.Containers.ListAsync(new FilterByProperty().Add("label", $"{ContainerLabEnvironment.OWNERSHIP_LABEL_KEY}={resolvedLabName}"), cancellationToken);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Best-effort cleanup in a finally block must never mask the assertion failure that got the test there.")]
	private static async Task DisposeBestEffortAsync(DeployedContainerLab lab)
	{
		try
		{
			await lab.DisposeAsync();
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			_ = ex;
		}
	}
}
