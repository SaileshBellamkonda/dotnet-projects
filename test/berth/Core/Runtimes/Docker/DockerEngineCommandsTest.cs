#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Docker;

/// <summary>
/// Covers the network, volume and engine commands against what the engine printed, without an engine. The recorded facts
/// about the engine are reduced to the fields that are read.
/// </summary>
public sealed class DockerEngineCommandsTest
{
	/// <summary>
	/// Networks are created, read, listed, connected and deleted.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task NetworkCommandsBuildTheirArguments()
	{
		string json = Recorded.Text("network-inspect.json");
		FakeCliRunner runner = new(FakeCliRunner.Success("id\n"), FakeCliRunner.Success(json), FakeCliRunner.Success("id\n"), FakeCliRunner.Success(json), FakeCliRunner.Success(string.Empty), FakeCliRunner.Success(string.Empty));
		IRuntimeNetworkOperations networks = new DockerRuntime(runner).Networks;

		GoldBull.Berth.Models.NetworksCreateParameters parameters = new()
		{
			Name = "net",
			Driver = "bridge",
			Options = new Dictionary<string, string> { ["o"] = "1" },
			Labels = new Dictionary<string, string> { ["l"] = "2" },
		};

		string id = await networks.CreateAsync(parameters, TestContext.Current.CancellationToken);
		var network = await networks.InspectAsync("net", TestContext.Current.CancellationToken);
		var listed = await networks.ListAsync(new FilterByProperty().Add("label", "l=2"), TestContext.Current.CancellationToken);
		await networks.ConnectAsync("net", "c", TestContext.Current.CancellationToken);
		await networks.DeleteAsync("net", TestContext.Current.CancellationToken);

		Assert.Equal("id", id);
		Assert.Equal(64, network.ID!.Length);
		Assert.StartsWith("berth-rec-", network.Name, StringComparison.Ordinal);
		Assert.Contains("berth.test", network.Labels!.Keys);
		Assert.Single(listed);
		Assert.Equal(
			[
				"network create --driver bridge --opt o=1 --label l=2 net",
				"network inspect --format {{json .}} net",
				"network ls --no-trunc --quiet --filter label=l=2",
				"network inspect --format {{json .}} id",
				"network connect net c",
				"network rm net",
			],
			Lines(runner));
	}

	/// <summary>
	/// Volumes are created, read, listed and deleted.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task VolumeCommandsBuildTheirArguments()
	{
		string json = Recorded.Text("volume-inspect.json");
		FakeCliRunner runner = new(FakeCliRunner.Success("vol\n"), FakeCliRunner.Success("anonymous\n"), FakeCliRunner.Success(json), FakeCliRunner.Success(string.Empty), FakeCliRunner.Success(string.Empty));
		IRuntimeVolumeOperations volumes = new DockerRuntime(runner).Volumes;

		Assert.Equal("vol", await volumes.CreateAsync(new() { Name = "vol", Labels = new Dictionary<string, string> { ["l"] = "1" } }, TestContext.Current.CancellationToken));
		Assert.Equal("anonymous", await volumes.CreateAsync(new(), TestContext.Current.CancellationToken));
		var volume = await volumes.InspectAsync("vol", TestContext.Current.CancellationToken);
		Assert.Empty(await volumes.ListAsync(null, TestContext.Current.CancellationToken));
		await volumes.DeleteAsync("vol", TestContext.Current.CancellationToken);

		Assert.StartsWith("berth-rec-", volume.Name, StringComparison.Ordinal);
		Assert.Contains("berth.test", volume.Labels!.Keys);
		Assert.Equal(
			["volume create --label l=1 vol", "volume create", "volume inspect --format {{json .}} vol", "volume ls --quiet", "volume rm vol"],
			Lines(runner));
	}

	/// <summary>
	/// A failed inspection that says nothing is not taken for resources that are gone.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task SilentInspectionFailureThrows()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("vol\n"), new CliResult(137, default, default));

		await Assert.ThrowsAsync<GoldBull.Berth.Models.DockerApiException>(() => new DockerRuntime(runner).Volumes.ListAsync(null, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// The names of a long listing are inspected in parts that fit on a Windows command line.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task LongListingIsInspectedInParts()
	{
		string[] names = [.. Enumerable.Range(0, 1000).Select(index => new string('v', 60) + index)];
		List<CliResult> results = [FakeCliRunner.Success(string.Join('\n', names))];
		results.AddRange(Enumerable.Range(0, 20).Select(_ => FakeCliRunner.Success(Recorded.Text("volume-inspect.json"))));
		FakeCliRunner runner = new([.. results]);

		var listed = await new DockerRuntime(runner).Volumes.ListAsync(null, TestContext.Current.CancellationToken);

		List<CliCommand> inspections = [.. runner.Commands.Skip(1)];
		Assert.True(inspections.Count > 1);
		Assert.Equal(inspections.Count, listed.Count);
		Assert.All(inspections, command => Assert.True(command.Arguments.Sum(argument => argument.Length + 1) < 9000));
		Assert.Equal(names, inspections.SelectMany(command => command.Arguments.Skip(4)));
	}

	/// <summary>
	/// The engine facts and version map to the models.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task EngineFactsAreRead()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(Recorded.Text("info.json")), FakeCliRunner.Success(Recorded.Text("version.json")), FakeCliRunner.Success(Recorded.Text("version.json")));
		IRuntimeSystemOperations system = new DockerRuntime(runner).System;

		var info = await system.GetInfoAsync(TestContext.Current.CancellationToken);
		var version = await system.GetVersionAsync(TestContext.Current.CancellationToken);

		Assert.False(await system.IsWindowsEngineAsync(TestContext.Current.CancellationToken));
		Assert.Equal("https://index.docker.io/v1/", info.IndexServerAddress);
		Assert.Equal("29.9.2", info.ServerVersion);
		Assert.True(info.MemTotal > 0);
		Assert.Empty(info.Labels!);
		Assert.Equal("1.56", version.APIVersion);
		Assert.Equal("linux", version.Os);
		Assert.Equal("amd64", version.Arch);
	}

	/// <summary>
	/// The messages about networks and volumes give the exception and its status.
	/// </summary>
	/// <param name="recording">The recorded error.</param>
	/// <param name="status">The expected status.</param>
	/// <param name="type">The expected exception type.</param>
	[Theory]
	[InlineData("missing-network-inspect.stderr.txt", HttpStatusCode.NotFound, typeof(GoldBull.Berth.Models.DockerNetworkNotFoundException))]
	[InlineData("missing-network-remove.stderr.txt", HttpStatusCode.NotFound, typeof(GoldBull.Berth.Models.DockerNetworkNotFoundException))]
	[InlineData("missing-volume-inspect.stderr.txt", HttpStatusCode.NotFound, typeof(GoldBull.Berth.Models.DockerApiException))]
	[InlineData("network-exists.stderr.txt", HttpStatusCode.Conflict, typeof(GoldBull.Berth.Models.DockerApiException))]
	[InlineData("already-connected.stderr.txt", HttpStatusCode.Conflict, typeof(GoldBull.Berth.Models.DockerApiException))]
	[InlineData("network-in-use.stderr.txt", HttpStatusCode.Conflict, typeof(GoldBull.Berth.Models.DockerApiException))]
	[InlineData("volume-in-use.stderr.txt", HttpStatusCode.Conflict, typeof(GoldBull.Berth.Models.DockerApiException))]
	public void RecordedFailureIsClassified(string recording, HttpStatusCode status, Type type)
	{
		GoldBull.Berth.Models.DockerApiException exception = CliError.ToException(CliResource.Network, FakeCliRunner.Failure(Recorded.Text(recording)));

		Assert.IsType(type, exception);
		Assert.Equal(status, exception.StatusCode);
	}

	private static IEnumerable<string> Lines(FakeCliRunner runner) => runner.Commands.Select(command => string.Join(' ', command.Arguments));
}
