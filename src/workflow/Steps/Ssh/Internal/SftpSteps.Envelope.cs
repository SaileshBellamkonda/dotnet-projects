// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh.Internal;

// What every operation runs inside: the resolved connection, the client, the telemetry and the failure that is kept
internal sealed partial class SftpSteps
{
	// A failure is kept in the workflow history, and its text can come from the server
	private const int MAX_FAILURE_LENGTH = 2_048;

	/// <summary>
	/// Resolves a connection, runs <paramref name="operation"/> with it, and records telemetry.
	/// </summary>
	/// <param name="connection">The per-request connection override, if any.</param>
	/// <param name="operation">Connects with the resolved connection and does the work of the step.</param>
	/// <param name="instruments">What records the run.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>The result of <paramref name="operation"/>.</returns>
	/// <exception cref="StepFailureException">
	/// Thrown when connection resolution fails, when the connection or the operation fails, or when <paramref name="operation"/> itself raises one.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "General exception handling is required so every SSH.NET and filesystem failure mode is converted to a StepFailureException for workflow error handling.")]
	private async Task<TResult> ExecuteAsync<TResult>(
		SshConnectionOverrideV1? connection,
		Func<SshConnectionContext, Task<TResult>> operation,
		Instruments instruments,
		CancellationToken cancellationToken)
	{
		instruments.Active.Add(1);
		instruments.Runs.Add(1);
		long startTimestamp = Stopwatch.GetTimestamp();

		SshConnectionContext? context = null;
		try
		{
			context = SshConnectionFactory.Create(_sshOptions, connection, _logger);
			return await operation(context).ConfigureAwait(false);
		}
		catch (SshConnectionException ex) when (context?.HostKeyRejectionReason is not null)
		{
			instruments.Failures.Add(1);
			_logger?.LogException(context.HostKeyRejectionReason, ex);
			throw new StepFailureException(context.HostKeyRejectionReason, ex);
		}
		catch (StepFailureException)
		{
			instruments.Failures.Add(1);
			throw;
		}
		// A cancellation requested through the step's own token is the dispatcher's signal (a lost lease, a pump abort or an
		// attempt timeout) and must reach it as a cancellation, not as a step failure.
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			instruments.Failures.Add(1);
			throw Failure(ex);
		}
		finally
		{
			context?.Dispose();
			instruments.Active.Add(-1);
			instruments.Duration.Record(Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp()).TotalMilliseconds);
		}
	}

	// A server knows the password it was sent and writes its own error text, so that text is checked before it is kept or logged
	private StepFailureException Failure(Exception error)
	{
		string message = error.Message;
		string details = error.ToString();
		bool holdsSecret = false;
		foreach (string? secret in (string?[])[_sshOptions.Password, _sshOptions.PrivateKeyPassphrase, _sshOptions.PrivateKey])
		{
			if (!string.IsNullOrEmpty(secret) && details.Contains(secret, StringComparison.Ordinal))
			{
				holdsSecret = true;
				message = message.Replace(secret, "***", StringComparison.Ordinal);
			}
		}

		if (!holdsSecret && message.Length <= MAX_FAILURE_LENGTH)
		{
			_logger?.LogException(message, error);
			return new StepFailureException(message, error);
		}

		// The exception itself would carry the text on, so it is left behind
		message = message.Length > MAX_FAILURE_LENGTH ? message[..MAX_FAILURE_LENGTH] : message;
		if (_logger is not null)
		{
			LogSftpFailure(_logger, message);
		}

		return new StepFailureException(message, failureDetails: null);
	}

	[LoggerMessage(LogLevel.Error, "SFTP step failed: {reason}")]
	private static partial void LogSftpFailure(ILogger logger, string reason);

	private SftpClient CreateClient(SshConnectionContext context)
	{
		SftpClient client = new(context.ConnectionInfo)
		{
			OperationTimeout = _sshOptions.SftpOperationTimeout,
		};
		client.KeepAliveInterval = _sshOptions.KeepAliveInterval;
		client.HostKeyReceived += context.OnHostKeyReceived;
		return client;
	}

	/// <summary>The counters and the duration of one operation.</summary>
	private sealed record Instruments(Counter<long> Runs, Counter<long> Failures, UpDownCounter<long> Active, Histogram<double> Duration)
	{
		public static Instruments Create(Meter meter, string operation)
			=> new(
				meter.CreateCounter<long>($"step.sftp.{operation}.runs"),
				meter.CreateCounter<long>($"step.sftp.{operation}.failures"),
				meter.CreateUpDownCounter<long>($"step.sftp.{operation}.active"),
				meter.CreateHistogram<double>($"step.sftp.{operation}.duration", "ms"));
	}
}
