#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Wslc;
using GoldBull.Berth.Tests.Runtimes.Docker;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Wslc;

/// <summary>
/// Covers the container commands without an engine. Command forms and error texts are those <c>wslc</c> 3.0.5.0 printed or
/// its sources of that version define.
/// </summary>
public sealed class WslcContainerCommandsTest
{
	// What a command prints when two uses of the session's channel meet.
	private const string SessionFailure = "Catastrophic failure\nError code: E_UNEXPECTED";

	/// <summary>
	/// The simple operations name their command and the container.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task SimpleOperationsBuildTheirArguments()
	{
		FakeCliRunner runner = new([.. Enumerable.Repeat(FakeCliRunner.Success("c\n"), 4)]);
		IRuntimeContainerOperations containers = new WslcRuntime(runner).Containers;
		using MemoryStream archive = new();

		await containers.StartAsync("c", TestContext.Current.CancellationToken);
		await containers.StopAsync("c", TestContext.Current.CancellationToken);
		await containers.RemoveAsync("c", TestContext.Current.CancellationToken);
		await containers.CopyToAsync("c", "/tmp", archive, TestContext.Current.CancellationToken);

		string[] commands = Commands(runner);

		Assert.Equal(["start c", "stop c", "rm --force --volumes c", "cp - c:/tmp"], commands);
	}

	/// <summary>
	/// A start that the session of <c>wslc</c> failed, and that left the container new, is run again.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task StartIsRunAgainAfterAFailureOfTheSession()
	{
		FakeCliRunner runner = new(FakeCliRunner.Failure(SessionFailure), FakeCliRunner.Success(Inspection("created")), FakeCliRunner.Success("c\n"));

		await new WslcRuntime(runner).Containers.StartAsync("c", TestContext.Current.CancellationToken);

		Assert.Equal(["start c", "inspect --type container c", "start c"], Commands(runner));
	}

	/// <summary>
	/// A start that keeps failing fails with the error of its last attempt.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task StartGivesUpAfterThreeAttempts()
	{
		CliResult failed = FakeCliRunner.Failure(SessionFailure);
		CliResult created = FakeCliRunner.Success(Inspection("created"));
		FakeCliRunner runner = new(failed, created, failed, created, failed);

		Models.DockerApiException exception = await Assert.ThrowsAsync<Models.DockerApiException>(() => new WslcRuntime(runner).Containers.StartAsync("c", TestContext.Current.CancellationToken));

		Assert.Contains("E_UNEXPECTED", exception.ResponseBody, StringComparison.Ordinal);
		Assert.Equal(5, runner.Commands.Count);
	}

	/// <summary>
	/// A container that ran is not started a second time.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task StartIsNotRunAgainForAContainerThatRan()
	{
		FakeCliRunner runner = new(FakeCliRunner.Failure(SessionFailure), FakeCliRunner.Success(Inspection("exited")));

		await Assert.ThrowsAsync<Models.DockerApiException>(() => new WslcRuntime(runner).Containers.StartAsync("c", TestContext.Current.CancellationToken));

		Assert.Equal(["start c", "inspect --type container c"], Commands(runner));
	}

	/// <summary>
	/// Another failure of a start is reported at once.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task StartFailsAtOnceForAnotherError()
	{
		FakeCliRunner runner = new(FakeCliRunner.Failure("Port is taken.\nError code: E_FAIL"));

		await Assert.ThrowsAsync<Models.DockerApiException>(() => new WslcRuntime(runner).Containers.StartAsync("c", TestContext.Current.CancellationToken));

		Assert.Equal(["start c"], Commands(runner));
	}

	/// <summary>
	/// An archive is the input, from a file, of <c>wslc cp -</c>, and a failed command fails the copy.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task CopyPassesTheArchiveFromAFile()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(string.Empty), FakeCliRunner.Failure("no such container"));
		IRuntimeContainerOperations containers = new WslcRuntime(runner).Containers;
		using MemoryStream archive = new([1, 2, 3]);

		await containers.CopyToAsync("c", "/a b", archive, TestContext.Current.CancellationToken);
		await Assert.ThrowsAnyAsync<Exception>(() => containers.CopyToAsync("c", "/", archive, TestContext.Current.CancellationToken));

		CliCommand copy = runner.Commands[0];
		Assert.Equal("wslc", copy.FileName);
		Assert.Equal(["cp", "-", "c:/a b"], copy.Arguments);
		Assert.Same(archive, copy.StandardInput);
		Assert.True(copy.InputFromFile);
	}

	/// <summary>
	/// Pausing fails and says what to do, without starting a command.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task PauseNamesTheWslRuntime()
	{
		FakeCliRunner runner = new();
		IRuntimeContainerOperations containers = new WslcRuntime(runner).Containers;

		NotSupportedException pause = await Assert.ThrowsAsync<NotSupportedException>(() => containers.PauseAsync("c", TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<NotSupportedException>(() => containers.UnpauseAsync("c", TestContext.Current.CancellationToken));

		Assert.Contains("'wsl'", pause.Message, StringComparison.Ordinal);
		Assert.Empty(runner.Commands);
	}

	/// <summary>
	/// The inspection asks for containers only and tells auto-removal from the label.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task InspectReadsAutoRemovalFromTheLabel()
	{
		string recorded = Recorded.Text("inspect-exited.json");
		string labelled = recorded.Replace("\"Labels\": {}", "\"Labels\": { \"org.testcontainers.auto-remove\": \"true\" }", StringComparison.Ordinal);
		FakeCliRunner runner = new(FakeCliRunner.Success(recorded), FakeCliRunner.Success(labelled));
		IRuntimeContainerOperations containers = new WslcRuntime(runner).Containers;

		Assert.False((await containers.InspectAsync("k1", TestContext.Current.CancellationToken)).HostConfig!.AutoRemove);
		Assert.True((await containers.InspectAsync("k1", TestContext.Current.CancellationToken)).HostConfig!.AutoRemove);
		Assert.Equal("inspect --type container k1", Commands(runner)[0]);
	}

	/// <summary>
	/// A container that is gone is reported as such.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task MissingContainerIsNotFound()
	{
		FakeCliRunner runner = new(FakeCliRunner.Failure(Recorded.Text("missing-inspect.stderr.txt")), FakeCliRunner.Failure(Recorded.Text("missing-stop.stderr.txt")));
		IRuntimeContainerOperations containers = new WslcRuntime(runner).Containers;

		await Assert.ThrowsAsync<Models.DockerContainerNotFoundException>(() => containers.InspectAsync("x", TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<Models.DockerContainerNotFoundException>(() => containers.StopAsync("x", TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// The list is read from an inspection, which may miss a container removed in between.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ListInspectsTheListedContainers()
	{
		CliResult partial = new(1, Encoding.UTF8.GetBytes(Recorded.Text("inspect-published.json")), Encoding.UTF8.GetBytes("Object not found: b\r\n"));
		FakeCliRunner runner = new(FakeCliRunner.Success("a\r\nb\r\n"), partial);
		FilterByProperty filters = [];
		filters.Add("label", "key=value");

		Models.ContainerListResponse entry = Assert.Single(await new WslcRuntime(runner).Containers.ListAsync(filters, TestContext.Current.CancellationToken));

		Assert.Equal("running", entry.State);
		Assert.Equal(["list --all --quiet --no-trunc --filter label=key=value", "inspect --type container a b"], Commands(runner));
	}

	/// <summary>
	/// An inspection that fails without saying why, or for another reason, fails the list.
	/// </summary>
	/// <param name="error">The error output.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("")]
	[InlineData("The session is gone.\nError code: E_FAIL")]
	public async Task ListFailsWithTheInspection(string error)
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("a\n"), new CliResult(1, Encoding.UTF8.GetBytes("[]"), Encoding.UTF8.GetBytes(error)));

		await Assert.ThrowsAsync<Models.DockerApiException>(() => new WslcRuntime(runner).Containers.ListAsync(null, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// A long list is inspected in several commands.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ListStaysBelowTheCommandLineLimit()
	{
		string ids = string.Join('\n', Enumerable.Range(0, 200).Select(static index => index.ToString("d64", System.Globalization.CultureInfo.InvariantCulture)));
		FakeCliRunner runner = new(FakeCliRunner.Success(ids), FakeCliRunner.Success("[]"), FakeCliRunner.Success("[]"));

		await new WslcRuntime(runner).Containers.ListAsync(null, TestContext.Current.CancellationToken);

		Assert.Equal(3, runner.Commands.Count);
		Assert.All(runner.Commands, static command => Assert.True(command.Arguments.Sum(static argument => argument.Length + 1) < 8100));
	}

	/// <summary>
	/// Waiting inspects until the container has ended and returns its exit code.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task WaitPollsUntilTheContainerEnded()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(Recorded.Text("inspect-published.json")), FakeCliRunner.Success(Recorded.Text("inspect-exited.json")));

		long exitCode = await new WslcRuntime(runner).Containers.WaitAsync("k1", TestContext.Current.CancellationToken);

		Assert.Equal(7, exitCode);
		Assert.Equal(2, runner.Commands.Count);
	}

	/// <summary>
	/// A container that was removed when it ended still has the exit code of the attached command.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task WaitAfterAnAttachedStartKeepsTheExitCodeOfARemovedContainer()
	{
		CliResult ended = new(3, Encoding.UTF8.GetBytes("out\n"), default);
		CliResult gone = FakeCliRunner.Failure(Recorded.Text("missing-inspect.stderr.txt"));
		FakeCliRunner runner = new(FakeCliRunner.Success(Recorded.Text("inspect-exited.json")), ended, gone, gone);
		IRuntimeContainerOperations containers = new WslcRuntime(runner).Containers;
		using MemoryStream output = new();

		Task copy = await containers.StartAttachedAsync("c", output, Stream.Null, TestContext.Current.CancellationToken, TestContext.Current.CancellationToken);
		await copy.ConfigureAwait(true);
		long exitCode = await containers.WaitAsync("c", TestContext.Current.CancellationToken);

		Assert.Equal(3, exitCode);
		Assert.Equal("out\n", Encoding.UTF8.GetString(output.ToArray()));
		Assert.Equal("start --attach c", Commands(runner)[1]);
	}

	/// <summary>
	/// An attached start that <c>wslc</c> refuses fails, even when the container is gone.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task RefusedAttachedStartThrows()
	{
		CliResult gone = FakeCliRunner.Failure(Recorded.Text("missing-inspect.stderr.txt"));
		FakeCliRunner runner = new(FakeCliRunner.Success(Recorded.Text("inspect-exited.json")), FakeCliRunner.Failure(Recorded.Text("missing-stop.stderr.txt")), gone);
		IRuntimeContainerOperations containers = new WslcRuntime(runner).Containers;

		await Assert.ThrowsAsync<Models.DockerContainerNotFoundException>(() => containers.StartAttachedAsync("c", Stream.Null, Stream.Null, TestContext.Current.CancellationToken, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// The exit code and output of an executed command come back.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ExecReturnsTheResultOfTheCommand()
	{
		FakeCliRunner runner = new(new CliResult(5, Encoding.UTF8.GetBytes("out\n"), Encoding.UTF8.GetBytes("err\n")), new CliResult(1, default, default));
		IRuntimeContainerOperations containers = new WslcRuntime(runner).Containers;

		var result = await containers.ExecAsync("c", ["sh", "-c", "exit 5"], TestContext.Current.CancellationToken);
		var silent = await containers.ExecAsync("c", ["false"], TestContext.Current.CancellationToken);

		Assert.Equal((5L, "out\n", "err\n"), (result.ExitCode, result.Stdout, result.Stderr));
		Assert.Equal(1L, silent.ExitCode);
		Assert.Equal(["exec", "c", "sh", "-c", "exit 5"], runner.Commands[0].Arguments);
	}

	/// <summary>
	/// A failure of <c>wslc</c> itself is not a result of the command.
	/// </summary>
	/// <param name="exitCode">The exit code of the process.</param>
	/// <param name="error">The error output.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData(1, "Container 'c' not found.\r\nError code: WSLC_E_CONTAINER_NOT_FOUND\r\n")]
	[InlineData(1, "The connection was reset.\r\nError code: WSAECONNRESET\r\n")]
	[InlineData(-1073741819, "")]
	public async Task ExecThrowsWhenTheCommandDidNotRun(int exitCode, string error)
	{
		FakeCliRunner runner = new(new CliResult(exitCode, default, Encoding.UTF8.GetBytes(error)));
		IRuntimeContainerOperations containers = new WslcRuntime(runner).Containers;

		await Assert.ThrowsAnyAsync<Models.DockerApiException>(() => containers.ExecAsync("c", ["true"], TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// An archive comes from the standard output into a file.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task CopyFromReturnsTheArchive()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("tar"));

		Stream archive = await new WslcRuntime(runner).Containers.CopyFromAsync("c", "/etc/x", TestContext.Current.CancellationToken);

		using StreamReader reader = new(archive);
		Assert.Equal("tar", await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
		Assert.Equal(["cp c:/etc/x -"], Commands(runner));
	}

	/// <summary>
	/// Times are passed in whole seconds, which is what <c>wslc</c> reads.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task LogsRequestBecomesOptions()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("line\n"));
		ContainerLogsRequest request = new() { Since = DateTimeOffset.FromUnixTimeSeconds(10), Until = DateTimeOffset.FromUnixTimeSeconds(20), Timestamps = true, Follow = true, Tail = 5 };

		await new WslcRuntime(runner).Containers.ReadLogsAsync("c", request, Stream.Null, Stream.Null, TestContext.Current.CancellationToken);

		Assert.Equal(["logs --timestamps --since 10 --until 20 --tail 5 --follow c"], Commands(runner));
	}

	/// <summary>
	/// Following only new output skips what was there before, since <c>wslc</c> rejects a tail of zero.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task FollowingNewOutputSkipsTheOldOutput()
	{
		CliResult before = new(0, Encoding.UTF8.GetBytes("old\n"), Encoding.UTF8.GetBytes("oldError\n"));
		CliResult followed = new(0, Encoding.UTF8.GetBytes("old\nnew\n"), Encoding.UTF8.GetBytes("oldError\nnewError\n"));
		FakeCliRunner runner = new(before, followed);
		using MemoryStream output = new();
		using MemoryStream error = new();

		await new WslcRuntime(runner).Containers.ReadLogsAsync("c", new ContainerLogsRequest { Tail = 0, Follow = true }, output, error, TestContext.Current.CancellationToken);

		Assert.Equal("new\n", Encoding.UTF8.GetString(output.ToArray()));
		Assert.Equal("newError\n", Encoding.UTF8.GetString(error.ToArray()));
		Assert.Equal(["logs c", "logs --follow c"], Commands(runner));
	}

	/// <summary>
	/// Lines written before the fraction of the second are left out, as they are by <c>docker</c>.
	/// </summary>
	/// <param name="timestamps">Whether the time stamps are asked for.</param>
	/// <param name="expected">The output.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData(false, "after\n")]
	[InlineData(true, "2026-12-25T17:15:29.683681000Z after\n")]
	public async Task LogsSinceKeepTheFraction(bool timestamps, string expected)
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("2026-12-25T17:15:29.100000000Z before\r\n2026-12-25T17:15:29.683681000Z after\r\n"));
		DateTimeOffset since = new DateTimeOffset(2026, 12, 25, 17, 15, 29, TimeSpan.Zero).AddMilliseconds(500);
		ContainerLogsRequest request = new() { Since = since, Timestamps = timestamps };
		using MemoryStream output = new();

		await new WslcRuntime(runner).Containers.ReadLogsAsync("c", request, output, Stream.Null, TestContext.Current.CancellationToken);

		Assert.Equal(expected, Encoding.UTF8.GetString(output.ToArray()));
		Assert.Equal([$"logs --timestamps --since {since.ToUnixTimeSeconds()} c"], Commands(runner));
	}

	private static string[] Commands(FakeCliRunner runner)
		=> [.. runner.Commands.Select(static command => string.Join(' ', command.Arguments))];

	private static string Inspection(string status)
		=> Recorded.Text("inspect-exited.json").Replace("\"exited\"", $"\"{status}\"", StringComparison.Ordinal);
}
