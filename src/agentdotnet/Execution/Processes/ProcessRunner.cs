// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;

using GoldBull.AgentDotNet.Execution.Build;

namespace GoldBull.AgentDotNet.Execution.Processes;

/// <summary>
/// Runs <c>dotnet</c> behind the command prefix and under the parallelism cap of the settings, with its output in a file.
/// </summary>
/// <remarks>
/// <para>
/// Arguments are passed as a list, never through a shell. Standard output and standard error are read while the command
/// runs and written to one log, line by line.
/// </para>
/// <para>
/// A cancellation or a passed deadline kills the process this type started and its descendants, and no other process.
/// </para>
/// </remarks>
/// <param name="settings">The command prefix and the parallelism cap.</param>
public sealed class ProcessRunner(ExecutionSettings settings)
{
	// A process left behind by the command, such as a build server, can keep the output open for good.
	private static readonly TimeSpan _drainTime = TimeSpan.FromSeconds(5);

	/// <summary>
	/// Gets the variables of the child process on top of the inherited ones; a <see langword="null"/> value removes one.
	/// </summary>
	internal IReadOnlyDictionary<string, string?>? Variables { get; init; }

	/// <summary>
	/// Runs one <c>dotnet</c> command.
	/// </summary>
	/// <param name="arguments">The arguments of <c>dotnet</c>.</param>
	/// <param name="workingDirectory">The folder to run in.</param>
	/// <param name="logPath">The file that receives the output; it is replaced.</param>
	/// <param name="deadline">How long the command may run, or <see langword="null"/> for no limit.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code, or why there is none.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="arguments"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="workingDirectory"/> or <paramref name="logPath"/> is blank.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public async Task<ProcessResult> RunDotnetAsync(
		IReadOnlyList<string> arguments,
		string workingDirectory,
		string logPath,
		TimeSpan? deadline = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(arguments);
		ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
		ArgumentException.ThrowIfNullOrWhiteSpace(logPath);
		cancellationToken.ThrowIfCancellationRequested();

		// A command prefix resolves "dotnet" itself.
		string[] command = settings.CommandPrefix.Count > 0
			? [.. settings.CommandPrefix, "dotnet", .. arguments]
			: [Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet", .. arguments];
		if (ProgramLocator.Find(command[0], Path.GetFullPath(workingDirectory)) is not string program)
		{
			return new ProcessResult(null, $"The program '{command[0]}' was not found.");
		}

		try
		{
			StreamWriter log = new(logPath, false, new UTF8Encoding(false));
			await using ConfiguredAsyncDisposable scope = log.ConfigureAwait(false);
			using Process process = Process.Start(CreateStart(program, command.Skip(1), workingDirectory))
				?? throw new InvalidOperationException($"The program '{program}' did not start.");
			return await WaitAsync(process, log, deadline, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException or AggregateException)
		{
			return new ProcessResult(null, exception.Message);
		}
	}

	private static async Task<ProcessResult> WaitAsync(Process process, StreamWriter log, TimeSpan? deadline, CancellationToken cancellationToken)
	{
		process.StandardInput.Close();
		Channel<string> lines = Channel.CreateUnbounded<string>();
		Task pumps = Task.WhenAll(PumpAsync(process.StandardOutput, lines.Writer), PumpAsync(process.StandardError, lines.Writer));
		Task written = WriteAsync(lines.Reader, log);

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		if (deadline is TimeSpan time)
		{
			limit.CancelAfter(time);
		}

		bool stopped = false;
		try
		{
			await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			stopped = true;
			process.Kill(entireProcessTree: true);
			await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
		}

		_ = await Task.WhenAny(pumps, Task.Delay(_drainTime, CancellationToken.None)).ConfigureAwait(false);
		_ = lines.Writer.TryComplete();
		await written.ConfigureAwait(false);
		cancellationToken.ThrowIfCancellationRequested();

		return stopped
			? new ProcessResult(null, $"The command did not finish within {deadline!.Value.TotalSeconds.ToString(CultureInfo.InvariantCulture)} seconds.")
			: new ProcessResult(process.ExitCode, null);
	}

	private ProcessStartInfo CreateStart(string program, IEnumerable<string> arguments, string workingDirectory)
	{
		ProcessStartInfo start = new(program, arguments)
		{
			WorkingDirectory = workingDirectory,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};

		// MSBuildLocator sets these in the tool's process; they would tie the build to the tool's SDK.
		start.Environment.Remove("MSBUILD_EXE_PATH");
		start.Environment.Remove("MSBuildExtensionsPath");
		start.Environment.Remove("MSBuildSDKsPath");
		start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
		start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
		if (settings.MaxParallelism is int cap)
		{
			start.Environment["DOTNET_PROCESSOR_COUNT"] = cap.ToString(CultureInfo.InvariantCulture);
		}

		if (WorkTreeLock.Inherit(Environment.GetEnvironmentVariable(WorkTreeLock.HELD_VARIABLE)) is string held)
		{
			start.Environment[WorkTreeLock.HELD_VARIABLE] = held;
		}

		foreach ((string name, string? value) in Variables ?? new Dictionary<string, string?>())
		{
			if (value is null)
			{
				start.Environment.Remove(name);
			}
			else
			{
				start.Environment[name] = value;
			}
		}

		return start;
	}

	private static async Task PumpAsync(StreamReader reader, ChannelWriter<string> lines)
	{
		try
		{
			while (await reader.ReadLineAsync().ConfigureAwait(false) is string line && lines.TryWrite(line))
			{
			}
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
		{
			// The run is over and its streams are closed.
		}
	}

	private static async Task WriteAsync(ChannelReader<string> lines, StreamWriter log)
	{
		await foreach (string line in lines.ReadAllAsync().ConfigureAwait(false))
		{
			await log.WriteLineAsync(line).ConfigureAwait(false);
		}
	}
}
