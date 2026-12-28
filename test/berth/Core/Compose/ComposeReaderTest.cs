#nullable enable

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using GoldBull.Berth.Compose;
using GoldBull.Berth.Models;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Tests.Runtimes.Docker;

namespace GoldBull.Berth.Tests.Compose;

public sealed class ComposeReaderTest
{
	private const string Json = """{"name":"p","services":{"a":{"image":"x","volumes":[{"type":"bind","source":"./d","target":"/d"}]}}}""";

	private static readonly string Folder = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "project"));

	private static readonly string ComposeFile = Path.Combine(Folder, "compose.yaml");

	private static readonly Dictionary<string, string> Variables = new() { ["TAG"] = "1" };

	private static readonly Dictionary<string, string> Labels = new() { ["session"] = "1" };

	[Theory]
	[InlineData("docker")]
	[InlineData("windows")]
	public async Task TheHostDockerReadsTheFilesWhereTheyAre(string name)
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(Json));
		FakeComposeRuntime runtime = new(name);

		ComposeProject project = await ReadAsync(runtime, runner, ComposeFile);

		CliCommand command = Assert.Single(runner.Commands);
		Assert.Equal("docker", command.FileName);
		Assert.Equal(["compose", "--project-name", "p", "--project-directory", Folder, "--file", ComposeFile, "config", "--no-path-resolution", "--format", "json"], command.Arguments);
		Assert.Equal("1", command.Environment!["TAG"]);
		Assert.Equal(Path.Combine(Folder, "d"), Assert.Single(project.Services["a"].Mounts).Source);
		Assert.Null(runtime.Created);
	}

	[Theory]
	[InlineData("wslc")]
	[InlineData("wsl")]
	[InlineData("nerdctl")]
	public async Task WithoutAHostDockerAContainerReadsTheFiles(string name)
	{
		FakeCliRunner runner = new();
		FakeComposeRuntime runtime = new(name) { Output = Json };

		ComposeProject project = await ReadAsync(runtime, runner, ComposeFile);

		CreateContainerParameters container = runtime.Created!;
		Assert.Equal(ComposeReader.CliImage, container.Image);
		Assert.Equal([ComposeReader.CliImage], runtime.Pulled);
		Assert.Equal(["docker"], container.Entrypoint);
		Assert.Equal(["compose", "--project-name", "p", "--project-directory", "/project", "--file", "/project/compose.yaml", "config", "--no-path-resolution", "--format", "json"], container.Cmd);
		Assert.Equal(["TAG=1"], container.Env);
		Assert.Equal("1", container.Labels["session"]);
		Mount mount = Assert.Single(container.HostConfig!.Mounts!);
		Assert.Equal(("bind", Folder, "/project", true), (mount.Type, mount.Source, mount.Target, mount.ReadOnly));
		Assert.True(runtime.Removed);
		Assert.Empty(runner.Commands);
		Assert.Equal(Path.Combine(Folder, "d"), Assert.Single(project.Services["a"].Mounts).Source);
	}

	[Fact]
	public async Task AFailureOfTheContainerCarriesItsErrorAndRemovesIt()
	{
		FakeComposeRuntime runtime = new("wsl") { ExitCode = 1, Error = "no such service" };

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync(runtime, new FakeCliRunner(), ComposeFile));

		Assert.Contains("no such service", exception.Message, StringComparison.Ordinal);
		Assert.True(runtime.Removed);
	}

	[Fact]
	public async Task AFailureOfTheHostDockerCarriesItsError()
	{
		FakeCliRunner runner = new(FakeCliRunner.Failure("bad yaml"));

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync(new FakeComposeRuntime("docker"), runner, ComposeFile));

		Assert.Contains("bad yaml", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AContainerDoesNotSeeAFileOutsideTheProjectFolder()
	{
		string outside = Path.Combine(Path.GetDirectoryName(Folder)!, "other.yaml");

		_ = await Assert.ThrowsAsync<NotSupportedException>(() => ReadAsync(new FakeComposeRuntime("wsl"), new FakeCliRunner(), ComposeFile, outside));
	}

	private static Task<ComposeProject> ReadAsync(IContainerRuntime runtime, ICliRunner runner, params string[] files)
		=> new ComposeReader(runtime, runner, Labels).ReadAsync(files.ToList(), "p", Variables, TestContext.Current.CancellationToken);
}
