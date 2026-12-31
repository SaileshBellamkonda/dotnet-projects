using System.ComponentModel;

namespace GoldBull.ContainerRuntimes.Cli;

/// <summary>
/// Runs a command whose standard input is a file that holds the whole input before the program starts.
/// </summary>
/// <remarks>
/// Output and error go into files too and are copied after the program has ended, so no end of a stream is ever awaited.
/// All three files are private and are deleted when their last handle closes, however the run ends.
/// </remarks>
internal static class FileInputRun
{
	/// <summary>
	/// Runs a command; see <see cref="ICliRunner.RunAsync" />.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="standardOutput">The destination of the standard output.</param>
	/// <param name="standardError">The destination of the standard error.</param>
	/// <param name="folder">The folder of the files.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the exit code.</returns>
	/// <exception cref="Win32Exception">The executable could not be started.</exception>
	/// <exception cref="IOException">The input file does not hold the whole input; the command did not run.</exception>
	/// <exception cref="PlatformNotSupportedException">The host is not Windows.</exception>
	public static async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, string folder, CancellationToken cancellationToken = default)
	{
		FileStream input = Create(folder, "stdin");
		await using (input.ConfigureAwait(false))
		{
			FileStream output = Create(folder, "stdout");
			await using (output.ConfigureAwait(false))
			{
				FileStream error = Create(folder, "stderr");
				await using (error.ConfigureAwait(false))
				{
					await FillAsync(input, command.StandardInput, cancellationToken)
						.ConfigureAwait(false);

					if (!OperatingSystem.IsWindows())
					{
						throw new PlatformNotSupportedException("Passing a file as the input of a command needs Windows.");
					}

					int exitCode = await WindowsProcess.RunAsync(command, input.SafeFileHandle, output.SafeFileHandle, error.SafeFileHandle, cancellationToken)
						.ConfigureAwait(false);

					await CopyFromStartAsync(output, standardOutput, cancellationToken)
						.ConfigureAwait(false);

					await CopyFromStartAsync(error, standardError, cancellationToken)
						.ConfigureAwait(false);

					return exitCode;
				}
			}
		}
	}

	private static FileStream Create(string folder, string role)
		=> PrivateFile.Create(Path.Combine(folder, $"berth-{role}-{Path.GetRandomFileName()}"), FileAccess.ReadWrite, FileOptions.DeleteOnClose);

	private static async Task FillAsync(FileStream file, Stream? input, CancellationToken cancellationToken)
	{
		if (input is null)
		{
			return;
		}

		long? expected = input.CanSeek ? input.Length - input.Position : null;

		await input.CopyToAsync(file, cancellationToken)
			.ConfigureAwait(false);

		// The program reads from the position of the handle, which taking the handle below sets to this one.
		file.Position = 0;

		// The length the program is told when it asks for the size of its input.
		long held = RandomAccess.GetLength(file.SafeFileHandle);

		if (expected is { } length && held != length)
		{
			throw new IOException($"The input file holds {held} of {length} bytes, so the command was not run.");
		}
	}

	private static async Task CopyFromStartAsync(FileStream file, Stream destination, CancellationToken cancellationToken)
	{
		file.Position = 0;

		await file.CopyToAsync(destination, cancellationToken)
			.ConfigureAwait(false);
	}
}
