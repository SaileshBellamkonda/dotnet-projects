#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Runs commands as child processes. The arguments are passed as a list and the streams as bytes.
/// </summary>
/// <param name="temporaryFolder">The folder of the files of <see cref="CliCommand.InputFromFile" />; the temporary folder of the user by default.</param>
internal sealed class CliRunner(string? temporaryFolder = null) : ICliRunner
{
	private const int BufferSize = 81920;

	/// <summary>
	/// Gets the lock that every start of a process by this library takes.
	/// </summary>
	/// <value>One lock for the whole process.</value>
	/// <remarks>
	/// A child of <see cref="Process.Start()" /> inherits every handle that is inheritable at that moment, so no such start may
	/// run while <see cref="WindowsProcess" /> has made handles inheritable. A child that inherits the files of
	/// <see cref="CliCommand.InputFromFile" /> keeps them until it ends. Starts by other code cannot be held back.
	/// </remarks>
	internal static Lock ProcessStartLock { get; } = new();

	/// <inheritdoc />
	public async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(standardOutput);
		ArgumentNullException.ThrowIfNull(standardError);
		cancellationToken.ThrowIfCancellationRequested();

		long traced = CliEventSource.Log.Start(command.FileName, command.Arguments);
		try
		{
			return await RunCommandAsync(command, traced, standardOutput, standardError, cancellationToken)
				.ConfigureAwait(false);
		}
		finally
		{
			CliEventSource.Log.Completed(traced);
		}
	}

	private async Task<int> RunCommandAsync(CliCommand command, long traced, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		if (command.InputFromFile)
		{
			if (command.Environment is { Count: > 0 })
			{
				throw new NotSupportedException("A command with its input from a file takes no environment variables.");
			}

			return await FileInputRun.RunAsync(command, standardOutput, standardError, temporaryFolder ?? Path.GetTempPath(), cancellationToken)
				.ConfigureAwait(false);
		}

		using Process process = new() { StartInfo = CreateStartInfo(command) };
		lock (ProcessStartLock)
		{
			process.Start();
		}

		// A task of its own: tasks that have completed already may be one and the same object.
		Task exited = ExitAsync();
		List<Task> pending =
		[
			WriteInputAsync(process.StandardInput.BaseStream, command.StandardInput, cancellationToken),
			CopyOutputAsync(process.StandardOutput.BaseStream, standardOutput, cancellationToken),
			CopyOutputAsync(process.StandardError.BaseStream, standardError, cancellationToken),
			exited,
		];

		try
		{
			// The first failure ends the run: a child whose output nobody reads any more would never exit.
			while (pending.Count > 0)
			{
				Task completed = await Task.WhenAny(pending)
					.ConfigureAwait(false);

				pending.Remove(completed);

				await completed
					.ConfigureAwait(false);
			}
		}
		catch
		{
			process.Kill(entireProcessTree: true);

			await process.WaitForExitAsync(CancellationToken.None)
				.ConfigureAwait(false);

			if (!exited.IsCompletedSuccessfully)
			{
				CliEventSource.Log.Exited(traced, process.ExitCode);
			}

			// The streams belong to the caller again when this method returns.
			await Task.WhenAll(pending)
				.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

			cancellationToken.ThrowIfCancellationRequested();
			throw;
		}

		return process.ExitCode;

		async Task ExitAsync()
		{
			await process.WaitForExitAsync(cancellationToken)
				.ConfigureAwait(false);
			CliEventSource.Log.Exited(traced, process.ExitCode);
		}
	}

	// On Windows a read of a child's redirected stream blocks its thread until there is data, also when it is called
	// asynchronously. On the thread pool, the commands that run long, such as the ones that keep the Docker of a WSL
	// distribution running, would take the threads that timers and other work need, so each stream has a thread of its own.
	private static Task CopyOutputAsync(Stream source, Stream destination, CancellationToken cancellationToken)
	{
		if (!OperatingSystem.IsWindows())
		{
			return source.CopyToAsync(destination, cancellationToken);
		}

		return Task.Factory.StartNew(
			() =>
			{
				byte[] buffer = new byte[BufferSize];
				int read;

				while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
				{
					cancellationToken.ThrowIfCancellationRequested();
					destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken)
						.AsTask()
						.GetAwaiter()
						.GetResult();
				}
			},
			cancellationToken,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default);
	}

	private static ProcessStartInfo CreateStartInfo(CliCommand command)
	{
		ProcessStartInfo startInfo = new(command.FileName)
		{
			CreateNoWindow = true,
			RedirectStandardError = true,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,

			// The default may write a byte order mark in front of the data.
			StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
			UseShellExecute = false,
		};

		foreach (string argument in command.Arguments)
		{
			startInfo.ArgumentList.Add(argument);
		}

		foreach ((string name, string value) in command.Environment ?? new Dictionary<string, string>())
		{
			startInfo.Environment[name] = value;
		}

		return startInfo;
	}

	private static async Task WriteInputAsync(Stream destination, Stream? input, CancellationToken cancellationToken)
	{
		await using (destination.ConfigureAwait(false))
		{
			if (input is null)
			{
				return;
			}

			byte[] buffer = new byte[BufferSize];
			int read;

			while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
			{
				try
				{
					await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken)
						.ConfigureAwait(false);
				}
				catch (IOException)
				{
					// The child closed its input; its exit code and error output say whether that was a failure.
					return;
				}
			}
		}
	}
}
