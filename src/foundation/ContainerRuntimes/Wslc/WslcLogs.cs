namespace GoldBull.ContainerRuntimes.Wslc;

/// <summary>
/// Reads the logs of a container with <c>wslc logs</c>, so that a request means what it means to <c>docker logs</c>.
/// </summary>
/// <remarks>
/// <c>wslc</c> rejects <c>--tail 0</c> and drops the fraction of a second of <c>--since</c>. For the first, the output
/// present before following is counted and skipped; for the second, the lines are filtered by their time stamps.
/// </remarks>
internal static class WslcLogs
{
	/// <summary>
	/// Writes the logs of a container.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	/// <param name="id">The container.</param>
	/// <param name="request">The part of the logs to read.</param>
	/// <param name="standardOutput">Receives the output of the container.</param>
	/// <param name="standardError">Receives the error output of the container.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	/// <exception cref="Models.DockerApiException">Thrown when the command fails.</exception>
	public static async Task ReadAsync(ICliRunner runner, string id, ContainerLogsRequest request, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
	{
		bool onlyNew = request.Tail == 0;

		if (onlyNew)
		{
			CountingStream output = new();
			await using (output.ConfigureAwait(false))
			{
				CountingStream error = new();
				await using (error.ConfigureAwait(false))
				{
					await RunAsync(runner, ["logs", id], output, error, cancellationToken)
						.ConfigureAwait(false);

					if (!request.Follow)
					{
						return;
					}

					SkipStream newOutput = new(standardOutput, output.Count);
					await using (newOutput.ConfigureAwait(false))
					{
						SkipStream newError = new(standardError, error.Count);
						await using (newError.ConfigureAwait(false))
						{
							await RunAsync(runner, ["logs", "--follow", .. request.Timestamps ? ["--timestamps"] : Array.Empty<string>(), id], newOutput, newError, cancellationToken)
								.ConfigureAwait(false);

							return;
						}
					}
				}
			}
		}

		bool filtered = request.Since is { } time && time.Ticks % TimeSpan.TicksPerSecond != 0;
		List<string> arguments = ["logs"];

		if (request.Timestamps || filtered)
		{
			arguments.Add("--timestamps");
		}

		if (request.Since is { } since)
		{
			arguments.AddRange(["--since", UnixSeconds(since)]);
		}

		if (request.Until is { } until)
		{
			arguments.AddRange(["--until", UnixSeconds(until)]);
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

		if (!filtered)
		{
			await RunAsync(runner, arguments, standardOutput, standardError, cancellationToken)
				.ConfigureAwait(false);

			return;
		}

		LineStream outputLines = new(line => Write(standardOutput, line));
		await using (outputLines.ConfigureAwait(false))
		{
			LineStream errorLines = new(line => Write(standardError, line));
			await using (errorLines.ConfigureAwait(false))
			{
				await RunAsync(runner, arguments, outputLines, errorLines, cancellationToken)
					.ConfigureAwait(false);

				outputLines.Complete();
				errorLines.Complete();
			}
		}

		void Write(Stream destination, string line)
		{
			int separator = line.IndexOf(' ', StringComparison.Ordinal);

			// A line without a time stamp is passed on as it is.
			if (separator > 0 && DateTimeOffset.TryParse(line.AsSpan(0, separator), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset written))
			{
				if (written < request.Since)
				{
					return;
				}

				if (!request.Timestamps)
				{
					line = line[(separator + 1)..];
				}
			}

			destination.Write(Encoding.UTF8.GetBytes(line + "\n"));
			destination.Flush();
		}
	}

	private static string UnixSeconds(DateTimeOffset time) => time.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

	// The error output of the container and that of a failed command share one stream, so its end is kept.
	private static async Task RunAsync(ICliRunner runner, IReadOnlyList<string> arguments, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		TailStream error = new(standardError);
		await using (error.ConfigureAwait(false))
		{
			int exitCode = await runner.RunAsync(new CliCommand(WslcCli.EXECUTABLE, arguments), standardOutput, error, cancellationToken)
				.ConfigureAwait(false);

			if (exitCode != 0)
			{
				throw CliError.ToException(CliResource.Container, new CliResult(exitCode, default, error.Tail));
			}
		}
	}

	private abstract class WriteOnlyStream : Stream
	{
		public override bool CanRead => false;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

		public abstract override void Write(ReadOnlySpan<byte> buffer);
	}

	private sealed class CountingStream : WriteOnlyStream
	{
		public long Count { get; private set; }

		public override void Write(ReadOnlySpan<byte> buffer) => Count += buffer.Length;

		public override void Flush()
		{
			// Nothing is kept.
		}
	}

	// The destination belongs to the caller and stays open.
	private sealed class SkipStream(Stream destination, long skip) : WriteOnlyStream
	{
		private long _skip = skip;

		public override void Write(ReadOnlySpan<byte> buffer)
		{
			int skipped = (int)Math.Min(_skip, buffer.Length);
			_skip -= skipped;

			if (skipped < buffer.Length)
			{
				destination.Write(buffer[skipped..]);
				destination.Flush();
			}
		}

		public override void Flush() => destination.Flush();
	}
}
