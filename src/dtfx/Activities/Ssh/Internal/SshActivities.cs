// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh.Internal;

/// <summary>
/// Provides SSH command execution and connectivity activity implementations for DTFx orchestrations, backed by SSH.NET.
/// </summary>
/// <remarks>
/// <para>
/// Every activity method resolves a connection via <see cref="SshConnectionFactory.Create"/>, connects an
/// <see cref="SshClient"/>, runs the requested operation, and tears the connection down again — SSH sessions are not
/// pooled or reused across activity executions. All operations are configured via <see cref="SshOptions"/>, with the
/// host and port optionally overridden per request.
/// </para>
/// <para>
/// This activity interface deliberately omits a <see cref="CancellationToken"/> parameter, matching every sibling
/// DTFx activity family (<c>IJsonHttpActivities</c>, <c>IEmailActivities</c>, <c>IDatabaseActivities</c>): the DTFx
/// worker always dispatches activity methods with <see cref="CancellationToken.None"/>, making a token parameter
/// inert. <see cref="SshOptions.ConnectionTimeout"/> and <see cref="SshOptions.CommandTimeout"/> are the only
/// protection against a hung command, and are load-bearing for that reason.
/// </para>
/// </remarks>
/// <seealso cref="ISshActivities"/>
/// <seealso cref="SshOptions"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection by the DTFx runtime and used as the implementation of ISshActivities, so it is not actually unused.")]
internal sealed class SshActivities : ISshActivities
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
	private readonly ILogger<SshActivities>? _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshActivities"/> class with required dependencies and telemetry instrumentation.
	/// </summary>
	/// <param name="sshOptions">The SSH configuration options containing connection target, credentials, and behavior settings.</param>
	/// <param name="logger">The optional logger instance for recording operation details and errors.</param>
	/// <param name="meterFactory">The optional meter factory for creating custom telemetry metrics. If <see langword="null"/>, uses <see cref="DTFxMeter.Instance"/>.</param>
	public SshActivities(
		SshOptions sshOptions,
		ILogger<SshActivities>? logger,
		IMeterFactory? meterFactory)
	{
		_sshOptions = sshOptions;
		_logger = logger;

		_meterV1 = meterFactory?.Create(DTFxMeter.METER_NAME, "V1", [new("ssh.host", sshOptions.Host ?? "(request)")])
			?? DTFxMeter.Instance;

		_executeCommandCountV1 = _meterV1.CreateCounter<long>("activity.ssh.execute_command.runs");
		_executeCommandFailureCountV1 = _meterV1.CreateCounter<long>("activity.ssh.execute_command.failures");
		_activeExecuteCommandV1 = _meterV1.CreateUpDownCounter<long>("activity.ssh.execute_command.active");
		_executeCommandDurationV1 = _meterV1.CreateHistogram<double>("activity.ssh.execute_command.duration", "ms");

		_executeScriptCountV1 = _meterV1.CreateCounter<long>("activity.ssh.execute_script.runs");
		_executeScriptFailureCountV1 = _meterV1.CreateCounter<long>("activity.ssh.execute_script.failures");
		_activeExecuteScriptV1 = _meterV1.CreateUpDownCounter<long>("activity.ssh.execute_script.active");
		_executeScriptDurationV1 = _meterV1.CreateHistogram<double>("activity.ssh.execute_script.duration", "ms");

		_testConnectionCountV1 = _meterV1.CreateCounter<long>("activity.ssh.test_connection.runs");
		_testConnectionFailureCountV1 = _meterV1.CreateCounter<long>("activity.ssh.test_connection.failures");
		_activeTestConnectionV1 = _meterV1.CreateUpDownCounter<long>("activity.ssh.test_connection.active");
		_testConnectionDurationV1 = _meterV1.CreateHistogram<double>("activity.ssh.test_connection.duration", "ms");
	}

	/// <summary>
	/// Resolves a connection, connects an <see cref="SshClient"/>, runs <paramref name="operation"/>, and records telemetry.
	/// </summary>
	/// <typeparam name="TResult">The activity result type.</typeparam>
	/// <param name="connection">The per-request connection override, if any.</param>
	/// <param name="operation">The operation to run against the connected client.</param>
	/// <param name="runCounter">The counter incremented once per invocation.</param>
	/// <param name="failureCounter">The counter incremented once per failed invocation.</param>
	/// <param name="activeCounter">The up-down counter tracking concurrently active invocations.</param>
	/// <param name="durationHistogram">The histogram recording invocation duration in milliseconds.</param>
	/// <param name="onConnectionFailure">
	/// Optional. When supplied, a transport-level failure (connection refused, authentication rejected, host key
	/// mismatch) is converted into a result via this delegate instead of throwing. A configuration failure
	/// (<see cref="DurableTaskFailureException"/> raised before or independent of the connection attempt) always
	/// throws regardless of this parameter.
	/// </param>
	/// <returns>The result of <paramref name="operation"/>, or the result of <paramref name="onConnectionFailure"/> if supplied and a transport failure occurred.</returns>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when connection resolution fails, when the connection or operation fails and <paramref name="onConnectionFailure"/> is not supplied, or when <paramref name="operation"/> itself raises one.
	/// </exception>
	private Task<TResult> ExecuteAsync<TResult>(
		SshConnectionOverrideV1? connection,
		Func<SshClient, SshConnectionContext, Task<TResult>> operation,
		Counter<long> runCounter,
		Counter<long> failureCounter,
		UpDownCounter<long> activeCounter,
		Histogram<double> durationHistogram,
		Func<Exception, TResult>? onConnectionFailure = null)
		=> SshOperationRunner.RunAsync(
			_sshOptions,
			connection,
			_logger,
			static connectionInfo => new SshClient(connectionInfo),
			operation,
			runCounter,
			failureCounter,
			activeCounter,
			durationHistogram,
			onConnectionFailure);

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <c>request.Command</c> is <see langword="null"/> or whitespace.</exception>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when the connection cannot be established, or when the command exits with a non-zero (or missing) status and <see cref="SshRequestOptions.OnNonZeroExitRaiseException"/> is set.
	/// </exception>
	public Task<SshCommandResultV1> ExecuteCommandV1Async(SshCommandRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Command);

		return ExecuteAsync(
			request.Connection,
			(client, _) => RunCommandAsync(client, request.Command, request.Options, request.CommandTimeout, commandNumber: null),
			_executeCommandCountV1, _executeCommandFailureCountV1,
			_activeExecuteCommandV1, _executeCommandDurationV1);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <c>request.Commands</c> is empty.</exception>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when the connection cannot be established, or when the sequence does not succeed and <see cref="SshRequestOptions.OnNonZeroExitRaiseException"/> is set.
	/// </exception>
	public Task<SshScriptResultV1> ExecuteScriptV1Async(SshScriptRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);
		if (request.Commands is not { Count: > 0 })
		{
			throw new ArgumentException("At least one command must be supplied.", nameof(request));
		}

		return ExecuteAsync(
			request.Connection,
			(client, _) => RunScriptAsync(client, request),
			_executeScriptCountV1, _executeScriptFailureCountV1,
			_activeExecuteScriptV1, _executeScriptDurationV1);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when the connection target or credentials are not configured. A transport-level failure (DNS,
	/// refused, authentication, or host key mismatch) is reported via the returned result's
	/// <see cref="SshConnectivityResultV1.Connected"/> and <see cref="SshConnectivityResultV1.Error"/> instead of throwing.
	/// </exception>
	public async Task<SshConnectivityResultV1> TestConnectionV1Async(SshConnectivityRequestV1 request)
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
				Error: ex.Message))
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
	/// <param name="commandNumber">The one-based position of the command in a script, named in a timeout failure, or <see langword="null"/> for a single command.</param>
	/// <returns>The command's result.</returns>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when the command's exit status is not zero (including <see langword="null"/>) and <see cref="SshRequestOptions.OnNonZeroExitRaiseException"/> is set.
	/// </exception>
	private async Task<SshCommandResultV1> RunCommandAsync(SshClient client, string commandText, SshRequestOptions options, TimeSpan? commandTimeout, int? commandNumber)
	{
		using SshCommand command = client.CreateCommand(commandText);
		command.CommandTimeout = commandTimeout ?? _sshOptions.CommandTimeout;

		bool skipOutput = (options & SshRequestOptions.SkipOutput) == SshRequestOptions.SkipOutput;
		bool returnOnError = (options & SshRequestOptions.OnErrorReturnOutput) == SshRequestOptions.OnErrorReturnOutput;
		bool raiseOnNonZero = (options & SshRequestOptions.OnNonZeroExitRaiseException) == SshRequestOptions.OnNonZeroExitRaiseException;

		long startTimestamp = Stopwatch.GetTimestamp();
		TimeSpan duration;

		// Both streams are read while the command runs, so the output past MaxOutputLength is dropped as it arrives instead of
		// piling up in SSH.NET until the command ends
		Task execution = command.ExecuteAsync(CancellationToken.None);
		bool discard = skipOutput && !returnOnError;
		Task<(string? Value, bool Truncated)> outputReader = BoundedOutputReader.ReadAsync(command.OutputStream, client.ConnectionInfo.Encoding, _sshOptions.MaxOutputLength, discard);
		Task<(string? Value, bool Truncated)> errorReader = BoundedOutputReader.ReadAsync(command.ExtendedOutputStream, client.ConnectionInfo.Encoding, _sshOptions.MaxOutputLength, discard);
		try
		{
			await SshOperationRunner.AwaitCommandAsync(execution, client.ConnectionInfo.Host, command.CommandTimeout, commandNumber).ConfigureAwait(false);
			duration = Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp());
		}
		finally
		{
			// The readers end when the streams are closed. SSH.NET closes them when the command ends; closing them here as well
			// ends the readers after a failure or a timeout, and what was already received stays readable
			await command.OutputStream.DisposeAsync().ConfigureAwait(false);
			await command.ExtendedOutputStream.DisposeAsync().ConfigureAwait(false);
			await Task.WhenAll(outputReader, errorReader).ConfigureAwait(false);
		}

		int? exitStatus = command.ExitStatus;
		bool succeeded = exitStatus == 0;

		SshCommandResultV1 result = new(commandText, exitStatus, ExitSignal: command.ExitSignal, Duration: duration);

		// SkipOutput guards the success path; OnErrorReturnOutput re-enables capture on the failure path only,
		// mirroring JsonHttpRequestOptions.SkipContent / OnErrorReturnContent.
		if (!skipOutput || (!succeeded && returnOnError))
		{
			(string? output, bool outputTruncated) = await outputReader.ConfigureAwait(false);
			(string? error, bool errorTruncated) = await errorReader.ConfigureAwait(false);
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
			// a TaskFailureException message is persisted in the DTFx orchestration history.
			throw new DurableTaskFailureException(
				SshFailureMessages.CommandFailed(client.ConnectionInfo.Host, result, includeStandardError: returnOnError));
		}

		return result;
	}

	/// <summary>
	/// Executes every command in <paramref name="request"/> in order on an already-connected client.
	/// </summary>
	/// <param name="client">The connected SSH client.</param>
	/// <param name="request">The script request.</param>
	/// <returns>The aggregate result of the sequence.</returns>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when the sequence does not fully succeed and <see cref="SshRequestOptions.OnNonZeroExitRaiseException"/> is set.
	/// </exception>
	private async Task<SshScriptResultV1> RunScriptAsync(SshClient client, SshScriptRequestV1 request)
	{
		List<SshCommandResultV1> results = new(request.Commands.Count);
		long startTimestamp = Stopwatch.GetTimestamp();
		bool completed = true;

		// The raise flag is masked off per command so a failing command's result still makes it into the
		// aggregate; the decision to raise is taken once, after every command that will run has run.
		SshRequestOptions perCommandOptions = request.Options & ~SshRequestOptions.OnNonZeroExitRaiseException;

		foreach (string commandText in request.Commands)
		{
			SshCommandResultV1 result = await RunCommandAsync(client, commandText, perCommandOptions, request.CommandTimeout, results.Count + 1).ConfigureAwait(false);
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
			throw new DurableTaskFailureException(
				SshFailureMessages.ScriptFailed(client.ConnectionInfo.Host, firstFailure, firstFailureIndex + 1));
		}

		return scriptResult;
	}
}
