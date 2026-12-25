#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;

using Microsoft.Extensions.Logging.Testing;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Docker;

/// <summary>
/// Covers the container commands against what the engine printed, without an engine. The recordings come from Docker 29.9.2;
/// the health log of the inspections is emptied.
/// </summary>
public sealed class DockerContainerCommandsTest
{
	/// <summary>
	/// The simple operations name their command and the container.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task SimpleOperationsBuildTheirArguments()
	{
		FakeCliRunner runner = new([.. Enumerable.Repeat(FakeCliRunner.Success("7\n"), 6)]);
		IRuntimeContainerOperations containers = new DockerRuntime(runner).Containers;

		await containers.StartAsync("c", TestContext.Current.CancellationToken);
		await containers.StopAsync("c", TestContext.Current.CancellationToken);
		await containers.PauseAsync("c", TestContext.Current.CancellationToken);
		await containers.UnpauseAsync("c", TestContext.Current.CancellationToken);
		await containers.RemoveAsync("c", TestContext.Current.CancellationToken);
		long exitCode = await containers.WaitAsync("c", TestContext.Current.CancellationToken);

		Assert.Equal(7, exitCode);
		Assert.Equal(
			["start c", "stop c", "pause c", "unpause c", "rm --force --volumes c", "wait c"],
			runner.Commands.Select(command => string.Join(' ', command.Arguments)));
	}

	/// <summary>
	/// The logs command takes the times in seconds.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task LogsRequestBecomesOptions()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("line\n"));
		using MemoryStream output = new();

		ContainerLogsRequest request = new()
		{
			Since = DateTimeOffset.FromUnixTimeSeconds(10),
			Until = DateTimeOffset.FromUnixTimeSeconds(20),
			Timestamps = true,
			Follow = true,
		};

		await new DockerRuntime(runner).Containers.ReadLogsAsync("c", request, output, Stream.Null, TestContext.Current.CancellationToken);

		Assert.Equal(["logs", "--timestamps", "--since", "10", "--until", "20", "--follow", "c"], Assert.Single(runner.Commands).Arguments);
		Assert.Equal("line\n"u8.ToArray(), output.ToArray());
	}

	/// <summary>
	/// A failed logs command is told apart from what a container writes to its error stream.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task FailedLogsThrow()
	{
		FakeCliRunner runner = new(FakeCliRunner.Failure(Recorded.Text("missing-inspect.stderr.txt")));

		await Assert.ThrowsAsync<GoldBull.Berth.Models.DockerContainerNotFoundException>(
			() => new DockerRuntime(runner).Containers.ReadLogsAsync("c", new(), Stream.Null, Stream.Null, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Filters are passed one by one, and the entries come from an inspection of the listed containers.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ListInspectsTheListedContainers()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("one\ntwo\n"), FakeCliRunner.Success(Recorded.Text("inspect-running.json") + Recorded.Text("inspect-stopped.json")));

		var entries = await new DockerRuntime(runner).Containers.ListAsync(new FilterByProperty().Add("label", "a=b"), TestContext.Current.CancellationToken);

		Assert.Equal(["ps", "--all", "--no-trunc", "--quiet", "--filter", "label=a=b"], runner.Commands[0].Arguments);
		Assert.Equal(["container", "inspect", "--format", "{{json .}}", "one", "two"], runner.Commands[1].Arguments);
		Assert.Equal(2, entries.Count);
		Assert.Equal("alpine:3.20.0", entries[0].Image);
		Assert.Contains("berth-rec-net", entries[0].NetworkSettings!.Networks!.Keys);
		Assert.NotNull(entries[1].Labels);
	}

	/// <summary>
	/// An empty listing inspects nothing.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task EmptyListNeedsNoInspection()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(string.Empty));

		Assert.Empty(await new DockerRuntime(runner).Containers.ListAsync(null, TestContext.Current.CancellationToken));
		Assert.Single(runner.Commands);
	}

	/// <summary>
	/// A container removed between the listing and the inspection is left out; another failure is not.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task RemovedContainerIsLeftOutOfTheList()
	{
		CliResult partly = FakeCliRunner.Failure(Recorded.Text("missing-inspect.stderr.txt")) with { Output = FakeCliRunner.Success(Recorded.Text("inspect-running.json")).Output };
		FakeCliRunner runner = new(FakeCliRunner.Success("one\ntwo\n"), partly, FakeCliRunner.Success("one\n"), FakeCliRunner.Failure(Recorded.Text("daemon-no-socket.stderr.txt")));
		IRuntimeContainerOperations containers = new DockerRuntime(runner).Containers;

		Assert.Single(await containers.ListAsync(null, TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<GoldBull.Berth.Models.DockerApiException>(() => containers.ListAsync(null, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// The inspection of a running container maps to the model.
	/// </summary>
	[Fact]
	public void RunningContainerIsRead()
	{
		var container = DockerContainerJson.ParseInspect(Recorded.Text("inspect-running.json"));

		Assert.Equal(64, container.ID!.Length);
		Assert.Equal("/berth-rec-run", container.Name);
		Assert.Equal(DateTimeKind.Utc, container.Created.Kind);
		Assert.Equal(2026, container.Created.Year);
		Assert.Equal("running", container.State!.Status);
		Assert.Equal("0001-01-01T00:00:00Z", container.State.FinishedAt);
		Assert.Equal("healthy", container.State.Health!.Status);
		Assert.Equal(0, container.State.Health.FailingStreak);

		var bindings = container.NetworkSettings!.Ports!["80/tcp"];
		Assert.Equal(["0.0.0.0", "::"], bindings.Select(binding => binding.HostIP));
		Assert.All(bindings, binding => Assert.Equal("35687", binding.HostPort));

		var endpoint = container.NetworkSettings.Networks!["berth-rec-net"];
		Assert.Equal("172.25.0.2", endpoint.IPAddress);
		Assert.Equal("172.25.0.1", endpoint.Gateway);
		Assert.Equal("ea:7b:11:7a:ae:d4", endpoint.MacAddress);
		Assert.Equal(["web", "db"], endpoint.Aliases);
	}

	/// <summary>
	/// A container without a health check has no health.
	/// </summary>
	[Fact]
	public void StoppedContainerHasNoHealth()
	{
		var container = DockerContainerJson.ParseInspect(Recorded.Text("inspect-stopped.json"));

		Assert.Equal("created", container.State!.Status);
		Assert.Null(container.State.Health);
		Assert.Empty(container.NetworkSettings!.Ports!);
	}

	/// <summary>
	/// The exit code of a command in a container is a result, not a failure.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ExecReturnsTheExitCodeOfTheCommand()
	{
		FakeCliRunner runner = new(FakeCliRunner.Failure("mine\n"));

		ExecResult result = await new DockerRuntime(runner).Containers.ExecAsync("c", ["sh", "-c", "exit 1"], TestContext.Current.CancellationToken);

		Assert.Equal(["exec", "c", "sh", "-c", "exit 1"], Assert.Single(runner.Commands).Arguments);
		Assert.Equal(1, result.ExitCode);
		Assert.Equal("mine\n", result.Stderr);
	}

	/// <summary>
	/// An exec the engine refuses is a failure.
	/// </summary>
	/// <param name="recording">The recorded error.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("exec-stopped.stderr.txt")]
	[InlineData("exec-paused.stderr.txt")]
	public async Task RefusedExecThrows(string recording)
	{
		FakeCliRunner runner = new(FakeCliRunner.Failure(Recorded.Text(recording)));

		GoldBull.Berth.Models.DockerApiException exception = await Assert.ThrowsAsync<GoldBull.Berth.Models.DockerApiException>(
			() => new DockerRuntime(runner).Containers.ExecAsync("c", ["true"], TestContext.Current.CancellationToken));

		Assert.Equal(HttpStatusCode.Conflict, exception.StatusCode);
	}

	/// <summary>
	/// The messages the engine prints give the exception and its status.
	/// </summary>
	/// <param name="recording">The recorded error.</param>
	/// <param name="status">The expected status.</param>
	/// <param name="type">The expected exception type.</param>
	[Theory]
	[InlineData("missing-inspect.stderr.txt", HttpStatusCode.NotFound, typeof(GoldBull.Berth.Models.DockerContainerNotFoundException))]
	[InlineData("missing-start.stderr.txt", HttpStatusCode.NotFound, typeof(GoldBull.Berth.Models.DockerContainerNotFoundException))]
	[InlineData("missing-image.stderr.txt", HttpStatusCode.NotFound, typeof(GoldBull.Berth.Models.DockerImageNotFoundException))]
	[InlineData("start-missing-network.stderr.txt", HttpStatusCode.NotFound, typeof(GoldBull.Berth.Models.DockerNetworkNotFoundException))]
	[InlineData("name-in-use.stderr.txt", HttpStatusCode.Conflict, typeof(GoldBull.Berth.Models.DockerApiException))]
	[InlineData("exec-stopped.stderr.txt", HttpStatusCode.Conflict, typeof(GoldBull.Berth.Models.DockerApiException))]
	[InlineData("exec-paused.stderr.txt", HttpStatusCode.Conflict, typeof(GoldBull.Berth.Models.DockerApiException))]
	[InlineData("pause-paused.stderr.txt", HttpStatusCode.Conflict, typeof(GoldBull.Berth.Models.DockerApiException))]
	[InlineData("unpause-running.stderr.txt", HttpStatusCode.Conflict, typeof(GoldBull.Berth.Models.DockerApiException))]
	[InlineData("removal-in-progress.stderr.txt", HttpStatusCode.Conflict, typeof(GoldBull.Berth.Models.DockerApiException))]
	[InlineData("port-allocated.stderr.txt", HttpStatusCode.Conflict, typeof(GoldBull.Berth.Models.DockerApiException))]
	[InlineData("cp-from-missing-path.stderr.txt", HttpStatusCode.NotFound, typeof(GoldBull.Berth.Models.DockerApiException))]
	[InlineData("daemon-unreachable.stderr.txt", HttpStatusCode.RequestTimeout, typeof(GoldBull.Berth.Models.DockerApiException))]
	[InlineData("daemon-no-socket.stderr.txt", HttpStatusCode.ServiceUnavailable, typeof(GoldBull.Berth.Models.DockerApiException))]
	public void RecordedFailureIsClassified(string recording, HttpStatusCode status, Type type)
	{
		GoldBull.Berth.Models.DockerApiException exception = CliError.ToException(CliResource.Container, FakeCliRunner.Failure(Recorded.Text(recording)));

		Assert.IsType(type, exception);
		Assert.Equal(status, exception.StatusCode);
	}

	/// <summary>
	/// The copy command names a missing container as a missing directory, so the container is inspected.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task CopyIntoMissingContainerThrowsNotFound()
	{
		string error = Recorded.Text("cp-to-missing-directory.stderr.txt");
		FakeCliRunner runner = new(FakeCliRunner.Failure(error), FakeCliRunner.Failure(Recorded.Text("missing-inspect.stderr.txt")), FakeCliRunner.Failure(error), FakeCliRunner.Success(Recorded.Text("inspect-running.json")));
		IRuntimeContainerOperations containers = new DockerRuntime(runner).Containers;

		await Assert.ThrowsAsync<GoldBull.Berth.Models.DockerContainerNotFoundException>(() => containers.CopyToAsync("c", "/d", Stream.Null, TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<GoldBull.Berth.Models.DockerApiException>(() => containers.CopyToAsync("c", "/d", Stream.Null, TestContext.Current.CancellationToken));
		Assert.Equal(["cp", "-", "c:/d"], runner.Commands[0].Arguments);
	}

	/// <summary>
	/// The published ports are on the host of the engine.
	/// </summary>
	/// <param name="dockerHost">The value of <c>DOCKER_HOST</c>.</param>
	/// <param name="insideContainer">Whether the test process runs in a container.</param>
	/// <param name="expected">The expected host.</param>
	[Theory]
	[InlineData(null, false, "127.0.0.1")]
	[InlineData("unix:///var/run/docker.sock", false, "127.0.0.1")]
	[InlineData("tcp://engine:2375", false, "engine")]
	[InlineData("ssh://user@remote", true, "remote")]
	[InlineData(null, true, "172.25.0.1")]
	public void PublishedPortHostFollowsTheEngine(string? dockerHost, bool insideContainer, string expected)
	{
		DockerRuntime runtime = new(new FakeCliRunner(), _ => dockerHost, () => insideContainer);

		Assert.Equal(expected, runtime.GetPublishedPortHost(DockerContainerJson.ParseInspect(Recorded.Text("inspect-running.json"))));
	}

	/// <summary>
	/// The override variable creates the driver from the default registry.
	/// </summary>
	[Fact]
	public void DriverIsRegistered()
	{
		IContainerRuntime runtime = RuntimeRegistry.Default.Create("docker", new FakeCliRunner());

		Assert.IsType<DockerRuntime>(runtime);
	}

	/// <summary>
	/// The temporary file of a copy from a container is readable by its owner only.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task CopiedArchiveIsPrivate()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no Unix file modes.");

		FakeCliRunner runner = new(FakeCliRunner.Success("archive"));

		using Stream archive = await new DockerRuntime(runner, _ => null).Containers.CopyFromAsync("id", "/file", TestContext.Current.CancellationToken);

		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Assert.IsType<FileStream>(archive).SafeFileHandle));
		}
	}

	/// <summary>
	/// The output is attached by the start itself, and the exit code of a container that ran is not a failure.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task StartAttachedKeepsTheOutputOfAShortRun()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(Recorded.Text("inspect-running.json").Replace("\"running\"", "\"exited\"", StringComparison.Ordinal)), new CliResult(3, "quick"u8.ToArray(), default), FakeCliRunner.Failure("error: no such object: c"));
		using MemoryStream output = new();

		Task copy = await new DockerRuntime(runner).Containers.StartAttachedAsync("c", output, Stream.Null, TestContext.Current.CancellationToken, TestContext.Current.CancellationToken);
		await copy.ConfigureAwait(true);

		Assert.Equal(["start", "--attach", "c"], runner.Commands[1].Arguments);
		Assert.Equal("quick"u8.ToArray(), output.ToArray());
	}

	/// <summary>
	/// A start the engine refuses throws, also when the refused container is removed at once.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task RefusedStartThrows()
	{
		FakeCliRunner runner = new(
			FakeCliRunner.Success(Recorded.Text("inspect-running.json").Replace("\"running\"", "\"created\"", StringComparison.Ordinal)),
			FakeCliRunner.Failure("Error response from daemon: network gone not found"),
			FakeCliRunner.Failure("error: no such object: c"));

		await Assert.ThrowsAsync<GoldBull.Berth.Models.DockerNetworkNotFoundException>(
			() => new DockerRuntime(runner).Containers.StartAttachedAsync("c", Stream.Null, Stream.Null, TestContext.Current.CancellationToken, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// A lookup of the engine address that hangs is given up.
	/// </summary>
	[Fact]
	public void HangingEngineLookupIsGivenUp()
	{
		DockerRuntime runtime = new(new HangingCliRunner(), _ => null, () => false, TimeSpan.FromMilliseconds(100));

		Assert.Null(runtime.EngineEndpoint);
	}

	/// <summary>
	/// An engine that does not answer counts as unavailable.
	/// </summary>
	[Fact]
	public void HangingProbeIsGivenUp()
	{
		DockerRuntime runtime = new(new HangingCliRunner(), _ => null);

		Assert.IsType<TimeoutException>(RuntimeProvider.Probe(runtime, TimeSpan.FromMilliseconds(100)));
	}

	/// <summary>
	/// The user and password of the engine address do not reach the log.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task RuntimeInformationOmitsTheUserOfTheAddress()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(Recorded.Text("info.json")), FakeCliRunner.Success(Recorded.Text("version.json")));
		FakeLogger logger = new();

		await new DockerSystemOperations(new DockerRuntime(runner, _ => "tcp://admin:hunter2@engine:2376"), logger).LogContainerRuntimeInfoAsync(TestContext.Current.CancellationToken);

		string message = logger.LatestRecord.Message;
		Assert.Contains("tcp://engine:2376", message, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", message, StringComparison.Ordinal);
		Assert.DoesNotContain("admin", message, StringComparison.Ordinal);
	}

	private sealed class HangingCliRunner : ICliRunner
	{
		public async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
		{
			await Task.Delay(Timeout.Infinite, cancellationToken)
				.ConfigureAwait(false);

			return 0;
		}
	}
}
