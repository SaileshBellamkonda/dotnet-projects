// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Runs a command as a child process.
/// </summary>
internal sealed class ProcessCommandRunner : ICommandRunner
{
	// A build server left behind inherits the pipes and keeps them open long after the command has ended.
	private static readonly TimeSpan _drainLimit = TimeSpan.FromSeconds(5);

	/// <inheritdoc />
	public async Task<CommandResult> RunAsync(IReadOnlyList<string> command, string workingDirectory, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);
		ArgumentOutOfRangeException.ThrowIfZero(command.Count);

		ProcessStartInfo startInfo = new(command[0])
		{
			WorkingDirectory = workingDirectory,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
		};

		foreach (string argument in command.Skip(1))
		{
			startInfo.ArgumentList.Add(argument);
		}

		OutputTally output = new();
		OutputTally error = new();
		long started = Stopwatch.GetTimestamp();
		using Process process = Process.Start(startInfo)
			?? throw new InvalidOperationException($"The process '{command[0]}' did not start.");
		Task drain = Task.WhenAll(
			DrainAsync(process.StandardOutput.BaseStream, output, cancellationToken),
			DrainAsync(process.StandardError.BaseStream, error, cancellationToken));

		TimeSpan elapsed;
		try
		{
			await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
			elapsed = Stopwatch.GetElapsedTime(started);
		}
		catch (OperationCanceledException)
		{
			process.Kill(entireProcessTree: true);
			throw;
		}

		try
		{
			await drain.WaitAsync(_drainLimit, cancellationToken).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			// The command has ended, so what is still unread is not its own output.
		}

		return new CommandResult(process.ExitCode, elapsed, output.Bytes + error.Bytes, output.Lines + error.Lines, output.FirstLine);
	}

	private static async Task DrainAsync(Stream stream, OutputTally tally, CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[8192];
		int read;
		while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
		{
			tally.Add(buffer.AsSpan(0, read));
		}
	}
}
