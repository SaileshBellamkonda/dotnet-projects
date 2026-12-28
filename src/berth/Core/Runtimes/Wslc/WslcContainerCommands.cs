#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;

namespace GoldBull.Berth.Runtimes.Wslc;

/// <summary>
/// The container operations of the <c>wslc</c> command.
/// </summary>
/// <param name="runtime">The runtime, which translates paths.</param>
/// <param name="runner">The runner that starts the commands.</param>
internal sealed class WslcContainerCommands(IContainerRuntime runtime, ICliRunner runner) : IRuntimeContainerOperations
{
	private const string Executable = WslcCli.Executable;

	private const int StartAttempts = 3;

	// Without the type, inspect also answers with an image, network or volume of the same name.
	private static readonly string[] Inspect = ["inspect", "--type", "container"];

	private static readonly TimeSpan StartPollInterval = TimeSpan.FromMilliseconds(50);

	private static readonly TimeSpan StartRetryDelay = TimeSpan.FromMilliseconds(500);

	private static readonly TimeSpan WaitPollInterval = TimeSpan.FromMilliseconds(200);

	// An attached command ends with the exit code of its container, which an auto-removed container no longer tells.
	private readonly ConcurrentDictionary<string, Task<int>> _attached = new(StringComparer.Ordinal);

	/// <inheritdoc />
	public async Task<IReadOnlyList<Models.ContainerListResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<string> inspections = await WslcCli.InspectListedAsync(runner, ["list", "--all", "--quiet", "--no-trunc"], Inspect, filters, CliResource.Container, cancellationToken)
			.ConfigureAwait(false);

		return [.. inspections.SelectMany(WslcContainerJson.ParseList)];
	}

	/// <inheritdoc />
	public async Task<Models.ContainerInspectResponse> InspectAsync(string id, CancellationToken cancellationToken = default)
	{
		CliResult result = await RunAsync([.. Inspect, id], cancellationToken)
			.ConfigureAwait(false);

		return WslcContainerJson.ParseInspect(result.OutputText);
	}

	/// <inheritdoc />
	public async Task<string> CreateAsync(Models.CreateContainerParameters parameters, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(parameters);

		ContainerEnvironment environment = ContainerEnvironment.Create(runtime.Name, parameters.Env ?? []);

		using EnvironmentFile? file = environment.FileLines.Count > 0 ? EnvironmentFile.Create(environment.FileLines) : null;

		CliCommand command = new(Executable, WslcCreateArguments.Build(parameters, runtime, environment, file?.Path))
		{
			Environment = environment.PassedVariables,
		};

		CliResult result = await runner.CaptureAsync(command, cancellationToken)
			.ConfigureAwait(false);

		return result.EnsureSuccess(CliResource.Container).OutputText.Trim();
	}

	/// <inheritdoc />
	/// <remarks>
	/// Up to version 3.0.5, <c>wslc</c> mounts a folder of Windows, when a container with such a mount starts, over the
	/// channel on which its session does other work too, without the lock of that channel
	/// (https://github.com/microsoft/WSL/pull/42243). Where two uses meet, one of them fails with <c>E_UNEXPECTED</c>;
	/// commands that run at the same time, of this process or of another, can meet so. A new container that such a failure
	/// left unstarted is started again.
	/// </remarks>
	public async Task StartAsync(string id, CancellationToken cancellationToken = default)
	{
		for (int attempt = 1; ; attempt++)
		{
			try
			{
				await RunAsync(["start", id], cancellationToken)
					.ConfigureAwait(false);

				return;
			}
			catch (Models.DockerApiException exception) when (attempt < StartAttempts && exception.ResponseBody?.Contains("Error code: E_UNEXPECTED", StringComparison.Ordinal) == true)
			{
				Models.State? state = await FindStateAsync(id, cancellationToken)
					.ConfigureAwait(false);

				// A container that ran, however briefly, must not run a second time.
				if (state?.Status != "created")
				{
					throw;
				}

				await Task.Delay(StartRetryDelay, cancellationToken)
					.ConfigureAwait(false);
			}
		}
	}

	/// <inheritdoc />
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned copy task disposes the source.")]
	public async Task<Task> StartAttachedAsync(string id, Stream standardOutput, Stream standardError, CancellationToken detachToken, CancellationToken cancellationToken = default)
	{
		Models.State? before = (await InspectAsync(id, cancellationToken).ConfigureAwait(false)).State;

		CancellationTokenSource client = CancellationTokenSource.CreateLinkedTokenSource(detachToken);

		// The start and the container share the error stream; its end is kept for the message of a failed start.
		TailStream error = new(standardError);

#pragma warning disable CA2025 // The copy task, awaited or returned below, disposes both once the command has ended.
		Task<int> attached = runner.RunAsync(new CliCommand(Executable, ["start", "--attach", id]), standardOutput, error, client.Token);
#pragma warning restore CA2025
		_attached[id] = attached;

		try
		{
			// A running container has nothing to wait for.
			if (before?.Status != "running")
			{
				await ConfirmStartAsync(id, before?.StartedAt, attached, error, cancellationToken)
					.ConfigureAwait(false);
			}
		}
		catch
		{
			_ = _attached.TryRemove(id, out _);

			await client.CancelAsync()
				.ConfigureAwait(false);

			await CopyAsync(attached, client, error)
				.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

			throw;
		}

#pragma warning disable CA2025 // The copy task owns both and disposes them when the command has ended.
		return CopyAsync(attached, client, error);
#pragma warning restore CA2025

		// The exit code is the one of the container, which is not a failure of the copying.
		static async Task CopyAsync(Task<int> attached, CancellationTokenSource client, TailStream error)
		{
			using (client)
			{
				await using (error.ConfigureAwait(false))
				{
					_ = await attached
						.ConfigureAwait(false);
				}
			}
		}
	}

	// The command that attaches does not say when the container started, so the container is asked.
	private async Task ConfirmStartAsync(string id, string? startedBefore, Task<int> attached, TailStream error, CancellationToken cancellationToken)
	{
		while (!attached.IsCompleted)
		{
			Models.State? state = await FindStateAsync(id, cancellationToken)
				.ConfigureAwait(false);

			if (state is null)
			{
				// Removed already: only the end of the command tells a failed start from a short run.
				await ((Task)attached).WaitAsync(cancellationToken)
					.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

				cancellationToken.ThrowIfCancellationRequested();
			}
			else if (state.StartedAt != startedBefore)
			{
				return;
			}
			else
			{
				_ = await Task.WhenAny(attached, Task.Delay(StartPollInterval, cancellationToken))
					.ConfigureAwait(false);

				cancellationToken.ThrowIfCancellationRequested();
			}
		}

		if (attached.IsCompletedSuccessfully && await attached.ConfigureAwait(false) == 0)
		{
			return;
		}

		Models.State? after = await FindStateAsync(id, cancellationToken)
			.ConfigureAwait(false);

		int exitCode = await attached
			.ConfigureAwait(false);

		// A container ends with 0 to 255; anything else is the command itself failing.
		bool ran = after is null
			? exitCode is >= 0 and <= 255 && !WslcCli.IsRefusal(Encoding.UTF8.GetString(error.Tail.Span))
			: after.StartedAt != startedBefore;

		if (!ran)
		{
			throw CliError.ToException(CliResource.Container, new CliResult(exitCode, default, error.Tail));
		}
	}

	private async Task<Models.State?> FindStateAsync(string id, CancellationToken cancellationToken)
	{
		try
		{
			return (await InspectAsync(id, cancellationToken).ConfigureAwait(false)).State;
		}
		catch (Models.DockerContainerNotFoundException)
		{
			return null;
		}
	}

	/// <inheritdoc />
	public Task StopAsync(string id, CancellationToken cancellationToken = default) => RunAsync(["stop", id], cancellationToken);

	/// <inheritdoc />
	/// <exception cref="NotSupportedException">Always: <c>wslc</c> cannot pause.</exception>
	public Task PauseAsync(string id, CancellationToken cancellationToken = default) => Task.FromException(PauseNotSupported());

	/// <inheritdoc />
	/// <exception cref="NotSupportedException">Always: <c>wslc</c> cannot pause.</exception>
	public Task UnpauseAsync(string id, CancellationToken cancellationToken = default) => Task.FromException(PauseNotSupported());

	/// <inheritdoc />
	public async Task RemoveAsync(string id, CancellationToken cancellationToken = default)
	{
		_ = await RunAsync(["rm", "--force", "--volumes", id], cancellationToken)
			.ConfigureAwait(false);

		_ = _attached.TryRemove(id, out _);
	}

	/// <inheritdoc />
	/// <remarks><c>wslc</c> has no <c>wait</c> command, so the container is inspected until it no longer runs.</remarks>
	public async Task<long> WaitAsync(string id, CancellationToken cancellationToken = default)
	{
		while (true)
		{
			try
			{
				CliResult result = await RunAsync([.. Inspect, id], cancellationToken)
					.ConfigureAwait(false);

				(string? status, long exitCode) = WslcContainerJson.ParseState(result.OutputText);

				if (status is not ("running" or "restarting" or "paused"))
				{
					return exitCode;
				}
			}
			catch (Models.DockerContainerNotFoundException) when (_attached.TryGetValue(id, out Task<int>? attached) && !attached.IsCanceled)
			{
				return await attached.WaitAsync(cancellationToken)
					.ConfigureAwait(false);
			}

			await Task.Delay(WaitPollInterval, cancellationToken)
				.ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	public async Task<ExecResult> ExecAsync(string id, IReadOnlyList<string> command, CancellationToken cancellationToken = default)
	{
		CliResult result = await runner.CaptureAsync(new CliCommand(Executable, ["exec", id, .. command]), cancellationToken)
			.ConfigureAwait(false);

		// The exit code is that of the command, unless wslc failed to run it.
		if (result.ExitCode is < 0 or > 255 || (result.ExitCode != 0 && result.Output.IsEmpty && WslcCli.IsRefusal(result.ErrorText)))
		{
			throw CliError.ToException(CliResource.Container, result);
		}

		return new ExecResult(result.OutputText, result.ErrorText, result.ExitCode);
	}

	/// <inheritdoc />
	public async Task ReadLogsAsync(string id, ContainerLogsRequest request, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		await WslcLogs.ReadAsync(runner, id, request, standardOutput, standardError, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <inheritdoc />
	/// <remarks>
	/// <c>wslc cp -</c> takes the length of the archive from its input when it starts, and copies nothing from a pipe that is
	/// written later, without failing. So a file that holds the whole archive is its input.
	/// </remarks>
	public async Task CopyToAsync(string id, string directory, Stream archive, CancellationToken cancellationToken = default)
	{
		CliCommand command = new(Executable, ["cp", "-", $"{id}:{directory}"]) { StandardInput = archive, InputFromFile = true };

		CliResult result = await runner.CaptureAsync(command, cancellationToken)
			.ConfigureAwait(false);

		_ = result.EnsureSuccess(CliResource.Container);
	}

	/// <inheritdoc />
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stream is returned to the caller, or disposed on failure.")]
	public async Task<Stream> CopyFromAsync(string id, string path, CancellationToken cancellationToken = default)
	{
		// A file keeps an archive of any size out of memory.
		FileStream archive = PrivateFile.Create(
			Path.Combine(Path.GetTempPath(), "berth-" + Path.GetRandomFileName() + ".tar"),
			FileAccess.ReadWrite,
			FileOptions.DeleteOnClose | FileOptions.Asynchronous);

		try
		{
			using MemoryStream error = new();

			int exitCode = await runner.RunAsync(new CliCommand(Executable, ["cp", $"{id}:{path}", "-"]), archive, error, cancellationToken)
				.ConfigureAwait(false);

			if (exitCode != 0)
			{
				throw CliError.ToException(CliResource.Container, new CliResult(exitCode, default, error.ToArray()));
			}

			archive.Position = 0;
			return archive;
		}
		catch
		{
			await archive.DisposeAsync()
				.ConfigureAwait(false);

			throw;
		}
	}

	// Which builder setting moves a container to wsl is for the builder to name.
	private static NotSupportedException PauseNotSupported()
		=> new($"The '{WslcRuntime.RuntimeName}' runtime cannot pause a container. Declare it on the builder with WithPauseSupport(), so that the container is created on the 'wsl' runtime.");

	private Task<CliResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
		=> WslcCli.RunAsync(runner, arguments, CliResource.Container, cancellationToken);
}
