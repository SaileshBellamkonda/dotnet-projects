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

		List<Task> pending =
		[
			WriteInputAsync(process.StandardInput.BaseStream, command.StandardInput, cancellationToken),
			process.StandardOutput.BaseStream.CopyToAsync(standardOutput, cancellationToken),
			process.StandardError.BaseStream.CopyToAsync(standardError, cancellationToken),
			process.WaitForExitAsync(cancellationToken),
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

			// The streams belong to the caller again when this method returns.
			await Task.WhenAll(pending)
				.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

			cancellationToken.ThrowIfCancellationRequested();
			throw;
		}

		return process.ExitCode;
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
