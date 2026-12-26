#nullable enable

using System;
using System.Linq;

using GoldBull.Berth.Runtimes.Docker;
using GoldBull.Berth.Runtimes.Wslc;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Wslc;

/// <summary>
/// Covers reading what <c>wslc</c> 3.0.5.0 printed, cut down to the fields that are read.
/// </summary>
public sealed class WslcJsonTest
{
	/// <summary>
	/// The published ports are at the top level of an inspected container, one binding per host address.
	/// </summary>
	[Fact]
	public void InspectReadsTopLevelPorts()
	{
		Models.ContainerInspectResponse container = WslcContainerJson.ParseInspect(Recorded.Text("inspect-published.json"));

		Assert.Equal("b9d0ed87cb056a6d8400fe6d77d1f2403a4ac509807f62c443ce5dcb2be77978", container.ID);
		Assert.Equal("/publish-all", container.Name);
		Assert.Equal(new DateTime(2026, 12, 25, 17, 16, 20, DateTimeKind.Utc), container.Created, TimeSpan.FromSeconds(1));
		Assert.Equal(
			["127.0.0.1 62246", "::1 62247"],
			container.NetworkSettings!.Ports!["80/tcp"].Select(binding => $"{binding.HostIP} {binding.HostPort}"));
		Assert.Equal("172.17.0.1", container.NetworkSettings.Networks!["bridge"].Gateway);
	}

	/// <summary>
	/// A running container has its state, no health without a health check, and the aliases of its networks.
	/// </summary>
	[Fact]
	public void InspectReadsStateAndNetworks()
	{
		Models.ContainerInspectResponse container = WslcContainerJson.ParseInspect(Recorded.Text("inspect-network-alias.json"));

		Assert.Equal("running", container.State!.Status);
		Assert.Equal("2026-12-25T17:15:05.1400539Z", container.State.StartedAt);
		Assert.Null(container.State.Health);
		Assert.Empty(container.NetworkSettings!.Ports!);
		Assert.Equal(["db", "0f700e9c85ad"], container.NetworkSettings.Networks!["net1"].Aliases);
		Assert.Equal("172.18.0.2", container.NetworkSettings.Networks["net1"].IPAddress);
	}

	/// <summary>
	/// A stopped container has the time it finished.
	/// </summary>
	[Fact]
	public void InspectReadsAnExitedContainer()
	{
		Models.State state = WslcContainerJson.ParseInspect(Recorded.Text("inspect-exited.json")).State!;

		Assert.Equal("exited", state.Status);
		Assert.Equal("2026-12-25T17:15:53.1337505Z", state.FinishedAt);
	}

	/// <summary>
	/// A list entry takes its labels from the inspection, where they are separate.
	/// </summary>
	[Fact]
	public void ListReadsLabelsFromInspection()
	{
		Models.ContainerListResponse entry = Assert.Single(WslcContainerJson.ParseList(Recorded.Text("inspect-published.json")));

		Assert.Equal("mirror.gcr.io/library/nginx:alpine", entry.Image);
		Assert.Equal("running", entry.State);
		Assert.Equal("NGINX Docker Maintainers <docker-maint@nginx.com>", entry.Labels!["maintainer"]);
		Assert.Contains("bridge", entry.NetworkSettings!.Networks!.Keys);
	}

	/// <summary>
	/// Images, networks and volumes have the Docker shape inside the array.
	/// </summary>
	[Fact]
	public void ImagesNetworksAndVolumesHaveTheDockerShape()
	{
		Models.ImageInspectResponse image = DockerJson.ParseImage(Assert.Single(WslcJson.Elements(Recorded.Text("image-inspect.json"))));
		Models.NetworkResponse network = DockerJson.ParseNetwork(Assert.Single(WslcJson.Elements(Recorded.Text("network-inspect.json"))));
		Models.VolumeResponse volume = DockerJson.ParseVolume(Assert.Single(WslcJson.Elements(Recorded.Text("volume-inspect.json"))));

		Assert.Equal(["mirror.gcr.io/library/alpine:3.22"], image.RepoTags);
		Assert.Equal("linux", image.Os);
		Assert.Empty(image.Config!.Labels!);
		Assert.Equal("nf-yes", network.Name);
		Assert.Equal("yes", network.Labels!["probe.filter"]);
		Assert.Equal("vf-yes", volume.Name);
		Assert.Equal("yes", volume.Labels!["probe.filter"]);
	}
}
