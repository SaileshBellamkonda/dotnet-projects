// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using Docker.DotNet;
using Docker.DotNet.Models;

using GoldBull.ContainerLab.Fixtures;
using GoldBull.ContainerLab.Runner;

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
	/// Deploys two live labs, A and B, then removes B's helper container through the Docker client (so that the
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
			using DockerClient client = new DockerClientBuilder().Build();

			// Every container of a lab carries the ownership label: the helper (alone, with no run-id label) and the node containers (both labels).
			IList<ContainerListResponse> liveBefore = await ListLabContainersAsync(client, liveLab.ResolvedLabName, cancellationToken);
			IList<ContainerListResponse> orphanBefore = await ListLabContainersAsync(client, orphanLab.ResolvedLabName, cancellationToken);
			ContainerListResponse orphanHelper = Assert.Single(orphanBefore, container => container.Labels?.ContainsKey(ContainerLabEnvironment.RUN_ID_LABEL_KEY) != true);
			List<ContainerListResponse> orphanNodes = [.. orphanBefore.Where(container => container.ID != orphanHelper.ID)];
			Assert.NotEmpty(orphanNodes);
			Assert.Contains(liveBefore, container => container.Labels?.ContainsKey(ContainerLabEnvironment.RUN_ID_LABEL_KEY) != true);

			IList<NetworkResponse> networksBefore = await client.Networks.ListNetworksAsync(new NetworksListParameters(), cancellationToken);
			NetworkResponse liveNetwork = Assert.Single(networksBefore, network => string.Equals(network.Name, $"clab-mgmt-{liveLab.ResolvedLabName[^8..]}", StringComparison.Ordinal));
			NetworkResponse orphanNetwork = Assert.Single(networksBefore, network => string.Equals(network.Name, $"clab-mgmt-{orphanLab.ResolvedLabName[^8..]}", StringComparison.Ordinal));

			// Remove B's helper: the node containers and the network are left behind.
			await client.Containers.RemoveContainerAsync(orphanHelper.ID, new ContainerRemoveParameters { Force = true }, cancellationToken);

			ContainerLabOrphanSweepResult result = await ContainerLabOrphanSweeper.SweepOrphansAsync(cancellationToken);

			// B's leftovers are gone.
			foreach (ContainerListResponse node in orphanNodes)
			{
				Assert.Contains(node.ID, result.RemovedContainerIds);
			}

			Assert.Contains(orphanNetwork.ID, result.RemovedNetworkIds);
			Assert.Empty(await ListLabContainersAsync(client, orphanLab.ResolvedLabName, cancellationToken));
			Assert.DoesNotContain(await client.Networks.ListNetworksAsync(new NetworksListParameters(), cancellationToken), network => network.ID == orphanNetwork.ID);

			// A, whose helper is alive, is untouched: nothing of it was removed, its containers are all still there and running, and so is its network.
			foreach (ContainerListResponse container in liveBefore)
			{
				Assert.DoesNotContain(container.ID, result.RemovedContainerIds);
			}

			Assert.DoesNotContain(liveNetwork.ID, result.RemovedNetworkIds);
			IList<ContainerListResponse> liveAfter = await ListLabContainersAsync(client, liveLab.ResolvedLabName, cancellationToken);
			Assert.Equal(liveBefore.Select(container => container.ID).Order(StringComparer.Ordinal), liveAfter.Select(container => container.ID).Order(StringComparer.Ordinal));
			Assert.All(liveAfter, container => Assert.Equal("running", container.State));
			Assert.Contains(await client.Networks.ListNetworksAsync(new NetworksListParameters(), cancellationToken), network => network.ID == liveNetwork.ID);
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
		using Process ended = Process.Start(new ProcessStartInfo("true"))!;
		string endedOwner = string.Create(CultureInfo.InvariantCulture, $"{ContainerLabOwner.Machine};{ended.Id};{ended.StartTime.ToUniversalTime().Ticks}");
		await ended.WaitForExitAsync(cancellationToken);

		using DockerClient client = new DockerClientBuilder().Build();
		string suffix = Guid.NewGuid().ToString("N")[..8];
		string abandoned = await StartHelperAsync(client, $"clab-sweep-abandoned-{suffix}", endedOwner, cancellationToken);
		string ours = await StartHelperAsync(client, $"clab-sweep-ours-{suffix}", ContainerLabOwner.Current, cancellationToken);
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
					await client.Containers.RemoveContainerAsync(id, new ContainerRemoveParameters { Force = true }, CancellationToken.None);
				}
				catch (DockerContainerNotFoundException)
				{
					// The sweep removed it.
				}
			}
		}
	}

	private static async Task<string> StartHelperAsync(DockerClient client, string labName, string owner, CancellationToken cancellationToken)
	{
		CreateContainerResponse created = await client.Containers.CreateContainerAsync(
			new CreateContainerParameters
			{
				Image = ContainerLabHostOptions.DEFAULT_IMAGE_TAG,
				Entrypoint = ["sleep"],
				Cmd = ["infinity"],
				Labels = new Dictionary<string, string> { [ContainerLabEnvironment.OWNERSHIP_LABEL_KEY] = labName, [ContainerLabEnvironment.OWNER_LABEL_KEY] = owner },
			},
			cancellationToken);
		_ = await client.Containers.StartContainerAsync(created.ID, new ContainerStartParameters(), cancellationToken);

		return created.ID;
	}

	private static Task<IList<ContainerListResponse>> ListLabContainersAsync(DockerClient client, string resolvedLabName, CancellationToken cancellationToken) =>
		client.Containers.ListContainersAsync(
			new ContainersListParameters
			{
				All = true,
				Filters = new Dictionary<string, IDictionary<string, bool>>
				{
					["label"] = new Dictionary<string, bool> { [$"{ContainerLabEnvironment.OWNERSHIP_LABEL_KEY}={resolvedLabName}"] = true },
				},
			},
			cancellationToken);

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
