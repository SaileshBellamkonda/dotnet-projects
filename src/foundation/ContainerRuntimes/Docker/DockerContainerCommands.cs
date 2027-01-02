namespace GoldBull.ContainerRuntimes.Docker;

/// <summary>
/// The container operations of the <c>docker</c> command.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="DockerContainerCommands" /> class.
/// </remarks>
/// <param name="runtime">The runtime, which translates paths.</param>
/// <param name="runner">The runner that starts the commands.</param>
internal sealed partial class DockerContainerCommands(IContainerRuntime runtime, ICliRunner runner) : IRuntimeContainerOperations
{
	private const string EXECUTABLE = DockerCli.EXECUTABLE;

	private static readonly string[] _inspect = ["container", "inspect", "--format", "{{json .}}"];

	private static readonly TimeSpan _startPollInterval = TimeSpan.FromMilliseconds(50);

	private static readonly TimeSpan _removalTimeout = TimeSpan.FromSeconds(30);

	private readonly IContainerRuntime _runtime = runtime;

	private readonly ICliRunner _runner = runner;

	/// <inheritdoc />
	public async Task<IReadOnlyList<Models.ContainerListResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default)
	{
		// The list command prints labels as one joined string, so the entries come from an inspection.
		string[] containers = await DockerCli.InspectListedAsync(_runner, ["ps", "--all", "--no-trunc", "--quiet"], _inspect, filters, CliResource.Container, cancellationToken)
			.ConfigureAwait(false);

		return [.. containers.Select(DockerContainerJson.ParseListEntry)];
	}

	/// <inheritdoc />
	public async Task<Models.ContainerInspectResponse> InspectAsync(string id, CancellationToken cancellationToken = default)
	{
		CliResult result = await RunAsync([.. _inspect, id], cancellationToken)
			.ConfigureAwait(false);

		return DockerContainerJson.ParseInspect(DockerCli.Lines(result.OutputText)[0]);
	}

	/// <inheritdoc />
	public async Task<string> CreateAsync(Models.CreateContainerParameters parameters, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(parameters);

		if (LinuxOnlySetting(parameters.HostConfig) is { } setting
			&& (_runtime is Windows.WindowsRuntime || await _runtime.System.IsWindowsEngineAsync(cancellationToken).ConfigureAwait(false)))
		{
			throw new RuntimeSettingNotSupportedException(_runtime.Name, new SettingRejection(setting, SupportedByAnotherRuntime: true));
		}

		ContainerEnvironment environment = ContainerEnvironment.Create(_runtime.Name, parameters.Env ?? []);

		using EnvironmentFile? file = environment.FileLines.Count > 0 ? EnvironmentFile.Create(environment.FileLines) : null;

		CliCommand command = new(EXECUTABLE, DockerCreateArguments.Build(parameters, _runtime, environment, file?.Path))
		{
			Environment = environment.PassedVariables,
		};

		CliResult result = await _runner.CaptureAsync(command, cancellationToken)
			.ConfigureAwait(false);

		string id = result.EnsureSuccess(CliResource.Container).OutputText.Trim();

		// An engine that lacks a limit creates the container without it and only warns.
		if (HasRestriction(parameters.HostConfig) && DiscardedLimit().Match(result.ErrorText) is { Success: true } discarded)
		{
			bool removed = await RemoveDiscardedAsync(id)
				.ConfigureAwait(false);

			throw new RuntimeSettingNotSupportedException(_runtime.Name, new SettingRejection(LimitOf(discarded.Value), SupportedByAnotherRuntime: true))
			{
				LeftContainerId = removed ? null : id,
			};
		}

		return id;
	}

	// Also after the caller has given up, and never for ever; the refusal of the setting is the failure to report.
	private async Task<bool> RemoveDiscardedAsync(string id)
	{
		using CancellationTokenSource limit = new(_removalTimeout);

		try
		{
			await RemoveAsync(id, limit.Token)
				.ConfigureAwait(false);
			return true;
		}
		catch (Exception exception) when (exception is Models.DockerApiException or OperationCanceledException or global::System.ComponentModel.Win32Exception)
		{
			// The container stays on the engine, which the refusal says.
			return false;
		}
	}

	// The settings that no Windows engine has.
	private static string? LinuxOnlySetting(Models.HostConfig? host)
		=> host switch
		{
			{ CapDrop.Count: > 0 } => "HostConfig.CapDrop",
			{ SecurityOpt.Count: > 0 } => "HostConfig.SecurityOpt",
			{ MemorySwap: not 0 } => "HostConfig.MemorySwap",
			{ PidsLimit: > 0 } => "HostConfig.PidsLimit",
			_ => null,
		};

	private static bool HasRestriction(Models.HostConfig? host)
		=> LinuxOnlySetting(host) is not null || host is { Memory: not 0 } or { NanoCPUs: not 0 };

	private static string LimitOf(string warning)
		=> warning.Contains("swap", StringComparison.OrdinalIgnoreCase) ? "HostConfig.MemorySwap"
			: warning.Contains("pids", StringComparison.OrdinalIgnoreCase) ? "HostConfig.PidsLimit"
			: warning.Contains("memory", StringComparison.OrdinalIgnoreCase) ? "HostConfig.Memory"
			: warning.Contains("cpu", StringComparison.OrdinalIgnoreCase) ? "HostConfig.NanoCPUs"
			: "HostConfig";

	// The whole warning line, such as "Your kernel does not support pids limit capabilities ... PIDs limit discarded".
	[GeneratedRegex(@"^.*(discarded|limited without swap|limits? (is|are|will be) ignored).*$", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant)]
	private static partial Regex DiscardedLimit();

	/// <inheritdoc />
	public Task StartAsync(string id, CancellationToken cancellationToken = default) => RunAsync(["start", id], cancellationToken);

	/// <inheritdoc />
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned copy task disposes the source.")]
	public async Task<Task> StartAttachedAsync(string id, Stream standardOutput, Stream standardError, CancellationToken detachToken, CancellationToken cancellationToken = default)
	{
		Models.State? before = (await InspectAsync(id, cancellationToken).ConfigureAwait(false)).State;

		CancellationTokenSource client = CancellationTokenSource.CreateLinkedTokenSource(detachToken);

		// The start and the container share the error stream; its end is kept for the message of a failed start.
		TailStream error = new(standardError);

#pragma warning disable CA2025 // The copy task, awaited or returned below, disposes both once the command has ended.
		Task<int> attached = _runner.RunAsync(new CliCommand(EXECUTABLE, ["start", "--attach", id]), standardOutput, error, client.Token);
#pragma warning restore CA2025

		try
		{
			// A running container has nothing to wait for. A paused one does not start, and the command says so.
			if (before?.Status != "running")
			{
				await ConfirmStartAsync(id, before?.StartedAt, attached, error, cancellationToken)
					.ConfigureAwait(false);
			}
		}
		catch
		{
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
				_ = await Task.WhenAny(attached, Task.Delay(_startPollInterval, cancellationToken))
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

		bool ran = after is null
			? !Encoding.UTF8.GetString(error.Tail.Span).StartsWith("Error response from daemon:", StringComparison.Ordinal)
			: after.StartedAt != startedBefore;

		if (ran)
		{
			return;
		}

		int exitCode = await attached
			.ConfigureAwait(false);

		throw CliError.ToException(CliResource.Container, new CliResult(exitCode, default, error.Tail));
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
	public Task PauseAsync(string id, CancellationToken cancellationToken = default) => RunAsync(["pause", id], cancellationToken);

	/// <inheritdoc />
	public Task UnpauseAsync(string id, CancellationToken cancellationToken = default) => RunAsync(["unpause", id], cancellationToken);

	/// <inheritdoc />
	public Task RemoveAsync(string id, CancellationToken cancellationToken = default) => RunAsync(["rm", "--force", "--volumes", id], cancellationToken);

	/// <inheritdoc />
	public async Task<long> WaitAsync(string id, CancellationToken cancellationToken = default)
	{
		CliResult result = await RunAsync(["wait", id], cancellationToken)
			.ConfigureAwait(false);

		return long.Parse(result.OutputText.Trim(), CultureInfo.InvariantCulture);
	}

	/// <inheritdoc />
	public async Task<ExecResult> ExecAsync(string id, IReadOnlyList<string> command, CancellationToken cancellationToken = default)
	{
		CliResult result = await _runner.CaptureAsync(new CliCommand(EXECUTABLE, ["exec", id, .. command]), cancellationToken)
			.ConfigureAwait(false);

		// The exit code is that of the command, unless the engine refused to run it.
		if (result.ExitCode != 0 && result.Output.IsEmpty && result.ErrorText.StartsWith("Error response from daemon: ", StringComparison.Ordinal))
		{
			throw CliError.ToException(CliResource.Container, result);
		}

		return new ExecResult(result.OutputText, result.ErrorText, result.ExitCode);
	}

	/// <inheritdoc />
	public async Task ReadLogsAsync(string id, ContainerLogsRequest request, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		List<string> arguments = ["logs"];

		if (request.Timestamps)
		{
			arguments.Add("--timestamps");
		}

		if (request.Since is { } since)
		{
			arguments.AddRange(["--since", UnixTime(since)]);
		}

		if (request.Until is { } until)
		{
			arguments.AddRange(["--until", UnixTime(until)]);
		}

		if (request.Tail is { } tail)
		{
			arguments.AddRange(["--tail", tail.ToString(CultureInfo.InvariantCulture)]);
		}

		if (request.Follow)
		{
			arguments.Add("--follow");
		}

		arguments.Add(id);

		// The error output of the container and that of a failed command share one stream, so its end is kept.
		TailStream error = new(standardError);
		await using (error.ConfigureAwait(false))
		{
			int exitCode = await _runner.RunAsync(new CliCommand(EXECUTABLE, arguments), standardOutput, error, cancellationToken)
				.ConfigureAwait(false);

			if (exitCode != 0)
			{
				throw CliError.ToException(CliResource.Container, new CliResult(exitCode, default, error.Tail));
			}
		}
	}

	// The command takes fractions of a second, which keep the output of an earlier run out.
	private static string UnixTime(DateTimeOffset time)
		=> ((time - DateTimeOffset.UnixEpoch).Ticks / (decimal)TimeSpan.TicksPerSecond).ToString("0.#######", CultureInfo.InvariantCulture);

	/// <inheritdoc />
	public async Task CopyToAsync(string id, string directory, Stream archive, CancellationToken cancellationToken = default)
	{
		CliCommand command = new(EXECUTABLE, ["cp", "-", $"{id}:{directory}"]) { StandardInput = archive };

		CliResult result = await _runner.CaptureAsync(command, cancellationToken)
			.ConfigureAwait(false);

		if (result.ExitCode == 0)
		{
			return;
		}

		// The command reports a missing container as a missing directory; inspecting it tells the two apart.
		if (result.ErrorText.Contains("must be a directory", StringComparison.Ordinal))
		{
			_ = await InspectAsync(id, cancellationToken)
				.ConfigureAwait(false);
		}

		throw CliError.ToException(CliResource.Container, result);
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
			MemoryStream error = new();
			await using (error.ConfigureAwait(false))
			{
				int exitCode = await _runner.RunAsync(new CliCommand(EXECUTABLE, ["cp", $"{id}:{path}", "-"]), archive, error, cancellationToken)
					.ConfigureAwait(false);

				if (exitCode != 0)
				{
					throw CliError.ToException(CliResource.Container, new CliResult(exitCode, default, error.ToArray()));
				}

				archive.Position = 0;
				return archive;
			}
		}
		catch
		{
			await archive.DisposeAsync()
				.ConfigureAwait(false);

			throw;
		}
	}

	private Task<CliResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
		=> DockerCli.RunAsync(_runner, arguments, CliResource.Container, cancellationToken);
}
