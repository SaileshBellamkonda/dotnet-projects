#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Configurations;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;

using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Docker;

/// <summary>
/// Pins how a container with an output consumer is started. Attaching forwards the signals of the test host to the
/// container, so only a container that would otherwise lose output is started attached.
/// </summary>
public sealed class OutputPathTest
{
	/// <summary>
	/// An auto-removed container that is not running yet is started attached; every other one is started and followed.
	/// </summary>
	/// <param name="autoRemove">Whether the engine removes the container.</param>
	/// <param name="status">The status before the start.</param>
	/// <param name="expected">The commands other than inspections.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData(true, "created", "start --attach c")]
	[InlineData(true, "running", "start c|logs --tail 0 --follow c")]
	[InlineData(false, "created", "start c|logs --follow c")]
	[InlineData(false, "exited", "start c|logs --since 1767225600.5 --follow c")]
	[InlineData(false, "running", "start c|logs --tail 0 --follow c")]
	public async Task StartPicksThePath(bool autoRemove, string status, string expected)
	{
		// The attached start inspects a second time before it starts.
		CliResult inspection = FakeCliRunner.Success(Inspection(autoRemove, status));
		CliResult nothing = FakeCliRunner.Success(string.Empty);
		FakeCliRunner runner = autoRemove && status != "running" ? new(inspection, inspection, nothing) : new(inspection, nothing, nothing);
		using IOutputConsumer consumer = Consume.RedirectStdoutAndStderrToStream(new MemoryStream(), new MemoryStream());

		IAsyncDisposable? output = await new DockerContainerOperations(new DockerRuntime(runner, _ => null), NullLogger.Instance)
			.StartWithOutputAsync("c", consumer, TestContext.Current.CancellationToken);

		Assert.NotNull(output);
		await output.DisposeAsync();

		Assert.Equal(expected, string.Join('|', runner.Commands.Where(command => command.Arguments[0] != "container").Select(command => string.Join(' ', command.Arguments))));
	}

	// The recorded inspection with the settings the choice depends on.
	private static string Inspection(bool autoRemove, string status)
	{
		string finishedAt = status == "exited" ? "2026-01-01T00:00:00.5Z" : "0001-01-01T00:00:00Z";

		return "{\"Id\":\"c\",\"State\":{\"Status\":\"" + status + "\",\"StartedAt\":\"0001-01-01T00:00:00Z\",\"FinishedAt\":\"" + finishedAt + "\"},"
			+ "\"HostConfig\":{\"AutoRemove\":" + (autoRemove ? "true" : "false") + "}}";
	}
}
