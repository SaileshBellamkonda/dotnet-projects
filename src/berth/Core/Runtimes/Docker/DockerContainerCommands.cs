#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GoldBull.Berth.Clients;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// The container operations of the <c>docker</c> command.
/// </summary>
internal sealed class DockerContainerCommands : IRuntimeContainerOperations
{
	private const string Executable = "docker";

	private readonly IContainerRuntime _runtime;

	private readonly ICliRunner _runner;

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerContainerCommands" /> class.
	/// </summary>
	/// <param name="runtime">The runtime, which translates paths.</param>
	/// <param name="runner">The runner that starts the commands.</param>
	public DockerContainerCommands(IContainerRuntime runtime, ICliRunner runner)
	{
		_runtime = runtime;
		_runner = runner;
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<Models.ContainerListResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default)
	{
		List<string> arguments = ["ps", "--all", "--no-trunc", "--quiet"];

		foreach ((string property, IDictionary<string, bool> values) in filters ?? [])
		{
			foreach (string value in values.Where(static value => value.Value).Select(static value => value.Key))
			{
				arguments.AddRange(["--filter", $"{property}={value}"]);
			}
		}

		CliResult listed = await RunAsync(arguments, cancellationToken)
			.ConfigureAwait(false);

		string[] ids = listed.OutputText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

		if (ids.Length == 0)
		{
			return [];
		}

		// The list command prints labels as one joined string, so the entries come from an inspection.
		CliResult inspected = await _runner.CaptureAsync(new CliCommand(Executable, ["container", "inspect", "--format", "{{json .}}", .. ids]), cancellationToken)
			.ConfigureAwait(false);

		// A container that was removed since the listing is left out; any other failure counts.
		if (inspected.ExitCode != 0 && !OnlyMissingContainers(inspected.ErrorText))
		{
			throw CliError.ToException(CliResource.Container, inspected);
		}

		return [.. Lines(inspected.OutputText).Select(DockerContainerJson.ParseListEntry)];
	}

	/// <inheritdoc />
	public async Task<Models.ContainerInspectResponse> InspectAsync(string id, CancellationToken cancellationToken = default)
	{
		CliResult result = await RunAsync(["container", "inspect", "--format", "{{json .}}", id], cancellationToken)
			.ConfigureAwait(false);

		return DockerContainerJson.ParseInspect(Lines(result.OutputText).First());
	}

	/// <inheritdoc />
	public async Task<string> CreateAsync(Models.CreateContainerParameters parameters, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(parameters);

		ContainerEnvironment environment = ContainerEnvironment.Create(_runtime.Name, parameters.Env ?? []);

		using EnvironmentFile? file = environment.FileLines.Count > 0 ? EnvironmentFile.Create(environment.FileLines) : null;

		CliCommand command = new(Executable, DockerCreateArguments.Build(parameters, _runtime, environment, file?.Path))
		{
			Environment = environment.PassedVariables,
		};

		CliResult result = await _runner.CaptureAsync(command, cancellationToken)
			.ConfigureAwait(false);

		return result.EnsureSuccess(CliResource.Container).OutputText.Trim();
	}

	/// <inheritdoc />
	public Task StartAsync(string id, CancellationToken cancellationToken = default) => RunAsync(["start", id], cancellationToken);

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
		CliResult result = await _runner.CaptureAsync(new CliCommand(Executable, ["exec", id, .. command]), cancellationToken)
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
			arguments.AddRange(["--since", since.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)]);
		}

		if (request.Until is { } until)
		{
			arguments.AddRange(["--until", until.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)]);
		}

		if (request.Follow)
		{
			arguments.Add("--follow");
		}

		arguments.Add(id);

		// The error output of the container and that of a failed command share one stream, so its end is kept.
		using TailStream error = new(standardError);

		int exitCode = await _runner.RunAsync(new CliCommand(Executable, arguments), standardOutput, error, cancellationToken)
			.ConfigureAwait(false);

		if (exitCode != 0)
		{
			throw CliError.ToException(CliResource.Container, new CliResult(exitCode, default, error.Tail));
		}
	}

	/// <inheritdoc />
	public async Task CopyToAsync(string id, string directory, Stream archive, CancellationToken cancellationToken = default)
	{
		CliCommand command = new(Executable, ["cp", "-", $"{id}:{directory}"]) { StandardInput = archive };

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
		FileStream archive = new(
			Path.Combine(Path.GetTempPath(), "berth-" + Path.GetRandomFileName() + ".tar"),
			new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Options = FileOptions.DeleteOnClose | FileOptions.Asynchronous });

		try
		{
			using MemoryStream error = new();

			int exitCode = await _runner.RunAsync(new CliCommand(Executable, ["cp", $"{id}:{path}", "-"]), archive, error, cancellationToken)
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

	private async Task<CliResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
	{
		CliResult result = await _runner.CaptureAsync(new CliCommand(Executable, arguments), cancellationToken)
			.ConfigureAwait(false);

		return result.EnsureSuccess(CliResource.Container);
	}

	private static string[] Lines(string text)
		=> text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

	private static bool OnlyMissingContainers(string error)
		=> Lines(error).All(static line => line.Contains("No such container", StringComparison.OrdinalIgnoreCase)
			|| line.Contains("No such object", StringComparison.OrdinalIgnoreCase));
}
