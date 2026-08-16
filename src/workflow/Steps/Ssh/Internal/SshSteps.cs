// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh.Internal;

/// <summary>
/// Provides SSH command execution and connectivity step implementations for workflows, backed by SSH.NET.
/// </summary>
/// <remarks>
/// <para>
/// Every step method resolves a connection via <see cref="SshConnectionFactory.Create"/>, connects an
/// <see cref="SshClient"/>, runs the requested operation, and tears the connection down again — SSH sessions are not
/// pooled or reused across step executions. All operations are configured via <see cref="SshOptions"/>, with the
/// host and port optionally overridden per request.
/// </para>
/// </remarks>
/// <seealso cref="ISshSteps"/>
/// <seealso cref="SshOptions"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection by the Workflow runtime and used as the implementation of ISshSteps, so it is not actually unused.")]
internal sealed class SshSteps : ISshSteps
{
	#region Meters
	private readonly Meter _meterV1;
	#endregion

	#region Meter V1 Counters
	private readonly Counter<long> _executeCommandCountV1;
	private readonly Counter<long> _executeCommandFailureCountV1;
	private readonly UpDownCounter<long> _activeExecuteCommandV1;
	private readonly Histogram<double> _executeCommandDurationV1;

	private readonly Counter<long> _executeScriptCountV1;
	private readonly Counter<long> _executeScriptFailureCountV1;
	private readonly UpDownCounter<long> _activeExecuteScriptV1;
	private readonly Histogram<double> _executeScriptDurationV1;

	private readonly Counter<long> _testConnectionCountV1;
	private readonly Counter<long> _testConnectionFailureCountV1;
	private readonly UpDownCounter<long> _activeTestConnectionV1;
	private readonly Histogram<double> _testConnectionDurationV1;
	#endregion

	private readonly SshOptions _sshOptions;
	private readonly ILogger<SshSteps>? _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshSteps"/> class with required dependencies and telemetry instrumentation.
	/// </summary>
	/// <param name="sshOptions">The SSH configuration options containing connection target, credentials, and behavior settings.</param>
	/// <param name="logger">The optional logger instance for recording operation details and errors.</param>
	/// <param name="meterFactory">The optional meter factory for creating custom telemetry metrics. If <see langword="null"/>, uses <see cref="WorkflowInfrastructureMeter.Instance"/>.</param>
	public SshSteps(
		SshOptions sshOptions,
		ILogger<SshSteps>? logger,
		IMeterFactory? meterFactory)
	{
		_sshOptions = sshOptions;
		_logger = logger;

		_meterV1 = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

		_executeCommandCountV1 = _meterV1.CreateCounter<long>("step.ssh.execute_command.runs");
		_executeCommandFailureCountV1 = _meterV1.CreateCounter<long>("step.ssh.execute_command.failures");
		_activeExecuteCommandV1 = _meterV1.CreateUpDownCounter<long>("step.ssh.execute_command.active");
		_executeCommandDurationV1 = _meterV1.CreateHistogram<double>("step.ssh.execute_command.duration", "ms");

		_executeScriptCountV1 = _meterV1.CreateCounter<long>("step.ssh.execute_script.runs");
		_executeScriptFailureCountV1 = _meterV1.CreateCounter<long>("step.ssh.execute_script.failures");
		_activeExecuteScriptV1 = _meterV1.CreateUpDownCounter<long>("step.ssh.execute_script.active");
		_executeScriptDurationV1 = _meterV1.CreateHistogram<double>("step.ssh.execute_script.duration", "ms");

		_testConnectionCountV1 = _meterV1.CreateCounter<long>("step.ssh.test_connection.runs");
		_testConnectionFailureCountV1 = _meterV1.CreateCounter<long>("step.ssh.test_connection.failures");
		_activeTestConnectionV1 = _meterV1.CreateUpDownCounter<long>("step.ssh.test_connection.active");
		_testConnectionDurationV1 = _meterV1.CreateHistogram<double>("step.ssh.test_connection.duration", "ms");
	}

	/// <summary>
	/// Resolves a connection, connects an <see cref="SshClient"/>, runs <paramref name="operation"/>, and records telemetry.
	/// </summary>
	/// <typeparam name="TResult">The step result type.</typeparam>
	/// <param name="connection">The per-request connection override, if any.</param>
	/// <param name="operation">The operation to run against the connected client.</param>
	/// <param name="runCounter">The counter incremented once per invocation.</param>
	/// <param name="failureCounter">The counter incremented once per failed invocation.</param>
	/// <param name="activeCounter">The up-down counter tracking concurrently active invocations.</param>
	/// <param name="durationHistogram">The histogram recording invocation duration in milliseconds.</param>
	/// <param name="onConnectionFailure">
	/// When not <see langword="null"/>, a transport-level failure (connection refused, authentication rejected, host key
	/// mismatch) is converted into a result via this delegate instead of throwing. A configuration failure
	/// (<see cref="StepFailureException"/> raised before or independent of the connection attempt) and a cancellation always
	/// throw regardless of this parameter.
	/// </param>
	/// <param name="cancellationToken">The token of the step, observed by the connect.</param>
	/// <returns>The result of <paramref name="operation"/>, or the result of <paramref name="onConnectionFailure"/> if supplied and a transport failure occurred.</returns>
	/// <exception cref="StepFailureException">
	/// Thrown when connection resolution fails, when the connection or operation fails and <paramref name="onConnectionFailure"/> is not supplied, or when <paramref name="operation"/> itself raises one.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "General exception handling is required so every SSH.NET failure mode is converted to a StepFailureException for workflow error handling.")]
	private async Task<TResult> ExecuteAsync<TResult>(
		SshConnectionOverrideV1? connection,
		Func<SshClient, SshConnectionContext, Task<TResult>> operation,
		Counter<long> runCounter,
		Counter<long> failureCounter,
		UpDownCounter<long> activeCounter,
		Histogram<double> durationHistogram,
		Func<Exception, TResult>? onConnectionFailure,
		CancellationToken cancellationToken)
	{
		activeCounter.Add(1);
		runCounter.Add(1);
		long startTimestamp = Stopwatch.GetTimestamp();

		SshConnectionContext? context = null;
		try
		{
			context = SshConnectionFactory.Create(_sshOptions, connection, _logger);

			using SshClient client = new(context.ConnectionInfo);
			client.KeepAliveInterval = _sshOptions.KeepAliveInterval;
			client.HostKeyReceived += context.OnHostKeyReceived;
			try
			{
				await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
				return await operation(client, context).ConfigureAwait(false);
			}
			finally
			{
				client.HostKeyReceived -= context.OnHostKeyReceived;
			}
		}
		catch (SshConnectionException ex) when (context?.HostKeyRejectionReason is not null)
		{
			// SSH.NET reports a rejected host key only as a generic connection failure; the real reason is
			// recovered from the context that observed it in SshConnectionContext.OnHostKeyReceived.
			failureCounter.Add(1);
			_logger?.LogException(context.HostKeyRejectionReason, ex);
			StepFailureException failure = new(context.HostKeyRejectionReason, ex);
			return onConnectionFailure is not null ? onConnectionFailure(failure) : throw failure;
		}
		catch (StepFailureException)
		{
			// Already shaped by SshConnectionFactory or the operation itself; never re-wrap, and never route a
			// configuration failure through onConnectionFailure.
			failureCounter.Add(1);
			throw;
		}
		// A cancellation requested through the step's own token is the dispatcher's signal (a lost lease, a pump abort or an
		// attempt timeout) and must reach it as a cancellation, not as a step failure or a connectivity result.
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			failureCounter.Add(1);
			_logger?.LogException(ex.Message, ex);
			return onConnectionFailure is not null ? onConnectionFailure(ex) : throw new StepFailureException(ex.Message, ex);
		}
		finally
		{
			context?.Dispose();
			activeCounter.Add(-1);
			durationHistogram.Record(Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp()).TotalMilliseconds);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <c>request.Command</c> is <see langword="null"/> or whitespace.</exception>
	/// <exception cref="StepFailureException">
	/// Thrown when the connection cannot be established, the command times out, or it exits with a non-zero (or missing) status and <see cref="SshRequestOptions.OnNonZeroExitRaiseException"/> is set.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled.</exception>
	public Task<SshCommandResultV1> ExecuteCommandV1Async(SshCommandRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Command);

		return ExecuteAsync(
			request.Connection,
			(client, _) => RunCommandAsync(client, request.Command, request.Options, request.CommandTimeout, commandNumber: null, cancellationToken),
			_executeCommandCountV1, _executeCommandFailureCountV1,
			_activeExecuteCommandV1, _executeCommandDurationV1,
			onConnectionFailure: null, cancellationToken);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <c>request.Commands</c> is empty.</exception>
	/// <exception cref="StepFailureException">
	/// Thrown when the connection cannot be established, a command times out, or the sequence does not succeed and <see cref="SshRequestOptions.OnNonZeroExitRaiseException"/> is set.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled.</exception>
	public Task<SshScriptResultV1> ExecuteScriptV1Async(SshScriptRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		if (request.Commands is not { Count: > 0 })
		{
			throw new ArgumentException("At least one command must be supplied.", nameof(request));
		}

		return ExecuteAsync(
			request.Connection,
			(client, _) => RunScriptAsync(client, request, cancellationToken),
			_executeScriptCountV1, _executeScriptFailureCountV1,
			_activeExecuteScriptV1, _executeScriptDurationV1,
			onConnectionFailure: null, cancellationToken);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// Thrown when the connection target or credentials are not configured. A transport-level failure (DNS,
	/// refused, authentication, or host key mismatch) is reported via the returned result's
	/// <see cref="SshConnectivityResultV1.Connected"/> and <see cref="SshConnectivityResultV1.Error"/> instead of throwing.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled.</exception>
	public async Task<SshConnectivityResultV1> TestConnectionV1Async(SshConnectivityRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		// Computed independently of SshConnectionFactory.Create so the failure result below can report the target
		// that was attempted even when Create's internal merge is never reached (e.g. it fails before returning).
		(string? mergedHost, int mergedPort) = SshConnectionFactory.MergeTarget(_sshOptions, request.Connection);
		long startTimestamp = Stopwatch.GetTimestamp();

		SshConnectivityResultV1 result = await ExecuteAsync(
			request.Connection,
			(client, context) => Task.FromResult(new SshConnectivityResultV1(
				Connected: client.IsConnected,
				Host: context.Host,
				Port: context.Port,
				ServerVersion: client.ConnectionInfo.ServerVersion,
				HostKeyName: context.HostKeyName,
				HostKeyFingerprintSha256: context.HostKeyFingerprintSha256)),
			_testConnectionCountV1, _testConnectionFailureCountV1,
			_activeTestConnectionV1, _testConnectionDurationV1,
			onConnectionFailure: ex => new SshConnectivityResultV1(
				Connected: false,
				Host: mergedHost ?? string.Empty,
				Port: mergedPort,
				Error: ex.Message),
			cancellationToken)
			.ConfigureAwait(false);

		return result with { Duration = Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp()) };
	}

	/// <summary>
	/// Executes a single command on an already-connected client and builds its result.
	/// </summary>
	/// <param name="client">The connected SSH client.</param>
	/// <param name="commandText">The command line to execute.</param>
	/// <param name="options">Flags controlling output capture and non-zero-exit behavior.</param>
	/// <param name="commandTimeout">An optional per-request command timeout, overriding <see cref="SshOptions.CommandTimeout"/>.</param>
	/// <param name="commandNumber">The 1-based position of the command in a script, or <see langword="null"/> for a single command.</param>
	/// <param name="cancellationToken">The token of the step; canceling it stops the wait for the command.</param>
	/// <returns>The command's result.</returns>
	/// <exception cref="StepFailureException">
	/// Thrown when the command's exit status is not zero (including <see langword="null"/>) and <see cref="SshRequestOptions.OnNonZeroExitRaiseException"/> is set.
	/// </exception>
	/// <exception cref="TimeoutException">Thrown when the command does not end within its timeout.</exception>
	private async Task<SshCommandResultV1> RunCommandAsync(SshClient client, string commandText, SshRequestOptions options, TimeSpan? commandTimeout, int? commandNumber, CancellationToken cancellationToken)
	{
		using SshCommand command = client.CreateCommand(commandText);
		command.CommandTimeout = commandTimeout ?? _sshOptions.CommandTimeout;

		long startTimestamp = Stopwatch.GetTimestamp();
		// ExecuteAsync returns a non-generic Task; standard output, standard error, and exit status are read from
		// SshCommand's properties after the await completes.
		await AwaitCommandAsync(command.ExecuteAsync(cancellationToken), client.ConnectionInfo.Host, command.CommandTimeout, commandNumber).ConfigureAwait(false);
		TimeSpan duration = Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp());

		int? exitStatus = command.ExitStatus;
		bool succeeded = exitStatus == 0;

		bool skipOutput = (options & SshRequestOptions.SkipOutput) == SshRequestOptions.SkipOutput;
		bool returnOnError = (options & SshRequestOptions.OnErrorReturnOutput) == SshRequestOptions.OnErrorReturnOutput;
		bool raiseOnNonZero = (options & SshRequestOptions.OnNonZeroExitRaiseException) == SshRequestOptions.OnNonZeroExitRaiseException;

		SshCommandResultV1 result = new(commandText, exitStatus, ExitSignal: command.ExitSignal, Duration: duration);

		// SkipOutput guards the success path; OnErrorReturnOutput re-enables capture on the failure path only,
		// mirroring JsonHttpRequestOptions.SkipContent / OnErrorReturnContent.
		if (!skipOutput || (!succeeded && returnOnError))
		{
			(string? output, bool outputTruncated) = Truncate(command.Result);
			(string? error, bool errorTruncated) = Truncate(command.Error);
			result = result with
			{
				Output = output,
				Error = error,
				OutputTruncated = outputTruncated,
				ErrorTruncated = errorTruncated,
			};
		}

		if (!succeeded && raiseOnNonZero)
		{
			// The message names the host and the exit status but never the command line, which can carry secrets.
			// It includes standard error only when the caller explicitly opted in via OnErrorReturnOutput;
			// a StepFailureException message is persisted in the workflow history.
			throw new StepFailureException(
				SshFailureMessages.CommandFailed(client.ConnectionInfo.Host, result, includeStandardError: returnOnError),
				failureDetails: null);
		}

		return result;
	}

	/// <summary>Awaits the execution of a remote command and replaces the exception of a command timeout.</summary>
	/// <param name="execution">The running execution of the command.</param>
	/// <param name="host">The host the command runs on.</param>
	/// <param name="commandTimeout">The timeout of the command.</param>
	/// <param name="commandNumber">The 1-based position of the command in a script, or <see langword="null"/> for a single command.</param>
	/// <returns>A task that completes when the command has ended.</returns>
	/// <exception cref="TimeoutException">Thrown when the command times out. The message names the host and the timeout only.</exception>
	/// <remarks>
	/// The message of the SSH.NET timeout exception repeats the whole command line, which can carry secrets, so that exception is
	/// neither kept as the cause nor logged.
	/// </remarks>
	[SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The task is the command execution started by the caller on the same asynchronous path.")]
	internal static async Task AwaitCommandAsync(Task execution, string host, TimeSpan commandTimeout, int? commandNumber)
	{
		try
		{
			await execution.ConfigureAwait(false);
		}
		catch (SshOperationTimeoutException)
		{
			throw new TimeoutException(SshFailureMessages.CommandTimedOut(host, commandTimeout, commandNumber));
		}
	}

	/// <summary>Truncates captured output to the configured maximum length.</summary>
	/// <param name="value">The captured standard output or standard error text.</param>
	/// <returns>
	/// <see langword="null"/> and <see langword="false"/> if <paramref name="value"/> is empty; otherwise the
	/// (possibly truncated) text and whether truncation occurred.
	/// </returns>
	private (string? Value, bool Truncated) Truncate(string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return (null, false);
		}

		int max = _sshOptions.MaxOutputLength;
		return max > 0 && value.Length > max ? (value[..max], true) : (value, false);
	}

	/// <summary>
	/// Executes every command in <paramref name="request"/> in order on an already-connected client.
	/// </summary>
	/// <param name="client">The connected SSH client.</param>
	/// <param name="request">The script request.</param>
	/// <param name="cancellationToken">The token of the step; canceling it stops the script.</param>
	/// <returns>The aggregate result of the sequence.</returns>
	/// <exception cref="StepFailureException">
	/// Thrown when the sequence does not fully succeed and <see cref="SshRequestOptions.OnNonZeroExitRaiseException"/> is set.
	/// </exception>
	private async Task<SshScriptResultV1> RunScriptAsync(SshClient client, SshScriptRequestV1 request, CancellationToken cancellationToken)
	{
		List<SshCommandResultV1> results = new(request.Commands.Count);
		long startTimestamp = Stopwatch.GetTimestamp();
		bool completed = true;

		// The raise flag is masked off per command so a failing command's result still makes it into the
		// aggregate; the decision to raise is taken once, after every command that will run has run.
		SshRequestOptions perCommandOptions = request.Options & ~SshRequestOptions.OnNonZeroExitRaiseException;

		foreach (string commandText in request.Commands)
		{
			SshCommandResultV1 result = await RunCommandAsync(client, commandText, perCommandOptions, request.CommandTimeout, results.Count + 1, cancellationToken).ConfigureAwait(false);
			results.Add(result);

			if (result.ExitStatus != 0 && !request.ContinueOnError)
			{
				completed = false;
				break;
			}
		}

		SshScriptResultV1 scriptResult = new(
			results,
			results.Count > 0 ? results[^1].ExitStatus : null,
			completed,
			Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp()));

		if (!scriptResult.AllSucceeded()
			&& (request.Options & SshRequestOptions.OnNonZeroExitRaiseException) == SshRequestOptions.OnNonZeroExitRaiseException)
		{
			int firstFailureIndex = results.FindIndex(static result => result.ExitStatus != 0);
			SshCommandResultV1? firstFailure = firstFailureIndex < 0 ? null : results[firstFailureIndex];
			throw new StepFailureException(
				SshFailureMessages.ScriptFailed(client.ConnectionInfo.Host, firstFailure, firstFailureIndex + 1),
				failureDetails: null);
		}

		return scriptResult;
	}
}
