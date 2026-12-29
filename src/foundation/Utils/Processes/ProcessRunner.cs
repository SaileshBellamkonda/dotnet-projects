// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;

namespace GoldBull.Utils.Processes;

/// <summary>Runs one program without a shell, with limits on its time and output.</summary>
/// <remarks>
/// <para>
/// It judges no exit code and holds no list of permitted programs: the caller decides what may run.
/// </para>
/// <para>
/// Ending a program also ends its descendants. A descendant that detached itself from the program, or whose parent has
/// ended already, is not found. After a gentle stop the program alone was asked: what it leaves running gets the rest of
/// the grace period and is then killed on Linux, and is left alone on other systems, which do not tell what it left.
/// </para>
/// <para>
/// The system can refuse to kill a program that changed to another user. A run that has to end such a program throws
/// <see cref="ProcessNotEndedException"/> and does not wait for it.
/// </para>
/// <para>
/// A process that the runner does not end and that keeps a pipe of the program open delays a run by a short time only, and
/// the output is then marked as truncated. On Unix nothing of the pipe stays behind. On Windows a pending read or write of
/// a pipe cannot be canceled: the pipe and one thread of the thread pool stay in use until that process closes it, so a
/// program that regularly leaves such a process behind uses up both.
/// </para>
/// </remarks>
[UnsupportedOSPlatform("browser")]
public static class ProcessRunner
{
	// How long the pipes are still read after the program ended; a child that inherited them can hold them open for ever.
	private static readonly TimeSpan _drainPeriod = TimeSpan.FromSeconds(2);

	// How often the children of a stopping program are looked at.
	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(50);

	private static readonly TimeSpan _longestTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

	private static readonly UTF8Encoding _inputEncoding = new(encoderShouldEmitUTF8Identifier: false);

	/// <summary>Runs a program and waits for it to end.</summary>
	/// <param name="request">The program, its input and its limits.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns how the program ran, also when it failed or was ended because it ran past
	/// its timeout.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> or a member it requires is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when a path is not fully qualified, the program is a batch file, or an argument or variable cannot be passed on.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the timeout or a limit is out of range.</exception>
	/// <exception cref="Win32Exception">Thrown when the program cannot be started.</exception>
	/// <exception cref="ProcessNotEndedException">
	/// Thrown when the program had to be ended, because of its timeout or of <paramref name="cancellationToken"/>, and the
	/// system refused. It may still run.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// Thrown when <paramref name="cancellationToken"/> is canceled; the program has been ended by then.
	/// </exception>
	public static Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default)
		=> RunAsync(request, static (process, entireTree) => process.Kill(entireTree), cancellationToken);

	// A test replaces the kill: only a program of another user refuses it, and a test cannot start one.
	internal static async Task<ProcessRunResult> RunAsync(ProcessRunRequest request, Action<Process, bool> kill, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ProcessStartInfo startInfo = CreateStartInfo(request);
		cancellationToken.ThrowIfCancellationRequested();

		if (!OperatingSystem.IsWindows() && request.StopGracePeriod > TimeSpan.Zero)
		{
			ProcessSignals.StopIgnoringInterrupt();
		}

		byte[]? input = request.StandardInput is null ? null : _inputEncoding.GetBytes(request.StandardInput);
		ProcessOutput output = request.StandardOutputTarget is { } target
			? new ProcessStreamOutput(target, request.MaxStandardOutputBytes)
			: new ProcessTextOutput(request.MaxOutputLength);
		ProcessTextOutput error = new(request.MaxOutputLength);

		using CancellationTokenSource timeout = new(request.Timeout);
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
		using CancellationTokenSource abandon = new();

		using Process process = new() { StartInfo = startInfo };
		long started = Stopwatch.GetTimestamp();
		_ = process.Start();

		bool timedOut = false;
		bool notEnded = false;
		ProcessStop ending = ProcessStop.None;
		TimeSpan duration;
		// Disposing a process leaves the streams that were used to their user, so each task closes its own.
		Task feeding = ProcessPipe.FeedAsync(process.StandardInput.BaseStream, input, abandon.Token);
		Action stopProgram = () => _ = TryKill(process, kill);
		Task reading = Task.WhenAll(
			output.ReadToEndAsync(process.StandardOutput.BaseStream, stopProgram, abandon.Token),
			error.ReadToEndAsync(process.StandardError.BaseStream, stopProgram, abandon.Token));
		try
		{
			try
			{
				await process.WaitForExitAsync(stop.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (stop.IsCancellationRequested)
			{
				if (!process.HasExited)
				{
					timedOut = timeout.IsCancellationRequested;
					ProcessStop? stopped = await StopAsync(process, request.StopGracePeriod, kill).ConfigureAwait(false);
					notEnded = stopped is null;
					ending = stopped.GetValueOrDefault();
				}
			}

			duration = Stopwatch.GetElapsedTime(started);
		}
		finally
		{
			if (!notEnded && !process.HasExited)
			{
				notEnded = !TryKill(process, kill);
			}

			abandon.CancelAfter(_drainPeriod);
			using (cancellationToken.UnsafeRegister(static source => ((CancellationTokenSource)source!).Cancel(), abandon))
			{
				// That the program may still run matters more than what was lost of its output.
				await Task.WhenAll(reading, feeding)
					.ConfigureAwait(notEnded ? ConfigureAwaitOptions.SuppressThrowing : ConfigureAwaitOptions.None);
			}
		}

		// Before the cancellation, which says that the program has been ended.
		if (notEnded)
		{
			throw new ProcessNotEndedException(process.Id);
		}

		cancellationToken.ThrowIfCancellationRequested();
		return new ProcessRunResult(process.ExitCode, output.Text, error.Text, output.Truncated || error.Truncated, timedOut, ending, duration);
	}

	private static ProcessStartInfo CreateStartInfo(ProcessRunRequest request)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.FileName, nameof(request));
		ArgumentNullException.ThrowIfNull(request.Arguments, nameof(request));
		ArgumentNullException.ThrowIfNull(request.Environment, nameof(request));
		ArgumentOutOfRangeException.ThrowIfNegative(request.MaxOutputLength, nameof(request));
		ArgumentOutOfRangeException.ThrowIfNegative(request.MaxStandardOutputBytes, nameof(request));
		if (request.Timeout != System.Threading.Timeout.InfiniteTimeSpan && (request.Timeout <= TimeSpan.Zero || request.Timeout > _longestTimeout))
		{
			throw new ArgumentOutOfRangeException(nameof(request), request.Timeout, "The timeout must be positive, or infinite.");
		}

		if (request.StopGracePeriod < TimeSpan.Zero || request.StopGracePeriod > _longestTimeout)
		{
			throw new ArgumentOutOfRangeException(nameof(request), request.StopGracePeriod, "The grace period must be zero or positive.");
		}

		if (!Path.IsPathFullyQualified(request.FileName) || (request.WorkingDirectory is not null && !Path.IsPathFullyQualified(request.WorkingDirectory)))
		{
			throw new ArgumentException("The program and the working directory must be fully qualified paths.", nameof(request));
		}

		string fileName = Path.GetFullPath(request.FileName);
		if (IsCommandScript(fileName))
		{
			throw new ArgumentException("A batch file (.bat or .cmd) is not run: Windows hands it to a shell.", nameof(request));
		}

		ProcessStartInfo startInfo = new()
		{
			FileName = fileName,
			WorkingDirectory = request.WorkingDirectory ?? string.Empty,
			UseShellExecute = false,
			// A program in a console of its own cannot be sent Ctrl+Break.
			CreateNoWindow = request.StopGracePeriod == TimeSpan.Zero,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardInputEncoding = _inputEncoding,
		};

		if (OperatingSystem.IsWindows())
		{
			// Ctrl+Break goes to a process group, which must not be the one of this process.
			startInfo.CreateNewProcessGroup = request.StopGracePeriod > TimeSpan.Zero;
		}

		foreach (string argument in request.Arguments)
		{
			ArgumentNullException.ThrowIfNull(argument, nameof(request));
			ThrowIfNullCharacter(argument);
			startInfo.ArgumentList.Add(argument);
		}

		startInfo.Environment.Clear();
		foreach ((string name, string value) in request.Environment)
		{
			// "A=B" as a name would set the variable A.
			if (name.Length == 0 || name.Contains('=', StringComparison.Ordinal))
			{
				throw new ArgumentException("A variable name must not be empty or hold an equals sign.", nameof(request));
			}

			ArgumentNullException.ThrowIfNull(value, nameof(request));
			ThrowIfNullCharacter(name);
			ThrowIfNullCharacter(value);
			startInfo.Environment.Add(name, value);
		}

		return startInfo;

		// The system would cut the text at the character without saying so.
		static void ThrowIfNullCharacter(string text)
		{
			if (text.Contains('\0', StringComparison.Ordinal))
			{
				throw new ArgumentException("An argument or a variable must not hold a null character.", nameof(request));
			}
		}
	}

	// Windows drops trailing dots and spaces from a file name, so "x.cmd." runs x.cmd.
	private static bool IsCommandScript(string fileName)
	{
		string name = Path.GetFileName(fileName.TrimEnd('.', ' ', Path.DirectorySeparatorChar));
		string extension = Path.GetExtension(name);
		return extension.Equals(".bat", StringComparison.OrdinalIgnoreCase)
			|| extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase)
			|| (OperatingSystem.IsWindows() && name.Contains(':', StringComparison.Ordinal));
	}

	// Null when the system refused to kill the program, which therefore is not waited for.
	private static async Task<ProcessStop?> StopAsync(Process process, TimeSpan gracePeriod, Action<Process, bool> kill)
	{
		IReadOnlyList<ProcessDescendant> descendants = [];
		if (gracePeriod > TimeSpan.Zero)
		{
			descendants = ProcessDescendant.Find(process.Id);
			if (ProcessSignals.TryInterrupt(process.Id))
			{
				using CancellationTokenSource grace = new(gracePeriod);
				try
				{
					await process.WaitForExitAsync(grace.Token).ConfigureAwait(false);
					while (descendants.Any(static descendant => descendant.IsRunning))
					{
						await Task.Delay(_pollInterval, grace.Token).ConfigureAwait(false);
					}

					return ProcessStop.Graceful;
				}
				catch (OperationCanceledException) when (grace.IsCancellationRequested)
				{
					if (process.HasExited)
					{
						KillAll(descendants);
						return ProcessStop.Graceful;
					}
				}
			}
		}

		bool killed = TryKill(process, kill);
		KillAll(descendants);
		if (!killed)
		{
			return null;
		}

		await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
		return ProcessStop.Killed;

		static void KillAll(IReadOnlyList<ProcessDescendant> processes)
		{
			foreach (ProcessDescendant descendant in processes)
			{
				descendant.Kill();
			}
		}
	}

	// False when the program runs on because the system refused to kill it.
	private static bool TryKill(Process process, Action<Process, bool> kill)
	{
		try
		{
			kill(process, true);
			return true;
		}
		catch (Exception exception) when (exception is Win32Exception or AggregateException or NotSupportedException)
		{
			// A descendant could not be ended. The program itself still has to be.
		}

		try
		{
			kill(process, false);
			return true;
		}
		catch (Win32Exception)
		{
			// It may also have ended meanwhile.
			return process.HasExited;
		}
	}
}
