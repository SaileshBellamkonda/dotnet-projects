// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Script.Internal;

/// <summary>The implementation of <see cref="IScriptSteps"/>.</summary>
/// <param name="options">The options of this registration.</param>
/// <param name="logger">Where a failed step is logged, if anywhere.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
/// <remarks>No failure and no log entry repeats an argument, a variable, the standard input or an output.</remarks>
internal sealed partial class ScriptSteps(
	ScriptStepOptions options,
	ILogger<ScriptSteps>? logger = null,
	IMeterFactory? meterFactory = null) : IScriptSteps
{
	private const string STEP = "Script/Run";

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	/// <summary>Gets what runs the program.</summary>
	/// <value><see cref="ProcessRunner"/>; a test replaces it for what a real program of the worker cannot be made to do.</value>
	internal Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> RunProgram { get; init; } = ProcessRunner.RunAsync;

	/// <inheritdoc/>
	public async Task<ScriptRunResultV1> RunV1Async(ScriptRunRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>("step.script_run.active");
		_meter.CreateCounter<long>("step.script_run.runs").Add(1);
		active.Add(1);
		try
		{
			return await RunAsync(request, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>("step.script_run.failures").Add(1);

			// Another message could repeat an argument, a value or a path, so only the type goes on
			StepFailureException failure = exception switch
			{
				StepFailureException refused => refused,
				_ => Refuse($"{STEP} failed with {exception.GetType().Name}."),
			};
			if (logger is not null)
			{
				LogFailedStep(logger, STEP, failure.Message);
			}

			throw failure;
		}
		finally
		{
			active.Add(-1);
		}
	}

	private static StepFailureException Refuse(string message) => new(message, (FailureDetails?)null);

	// Everything is checked before the program starts.
	private async Task<ScriptRunResultV1> RunAsync(ScriptRunRequestV1 request, CancellationToken cancellationToken)
	{
		(string name, ScriptCommandOptions command) = FindCommand(request.Command);
		int[] successExitCodes = request.SuccessExitCodes is { } codes ? [.. codes] : throw Refuse("SuccessExitCodes must not be null.");
		TimeSpan timeout = CheckTimeout(request.Timeout);
		if (request.StandardInput is not null && !command.AllowStandardInput)
		{
			throw Refuse($"The command '{name}' takes no standard input.");
		}

		ProcessRunRequest process = new()
		{
			FileName = command.FileName,
			Arguments = BuildArguments(name, command, request.Arguments, cancellationToken),
			Environment = BuildEnvironment(name, command, request),
			WorkingDirectory = CheckFolders(name, command, request.WorkingDirectory),
			StandardInput = request.StandardInput,
			Timeout = timeout,
			MaxOutputLength = options.MaxOutputLength,
		};

		ProcessRunResult result;
		try
		{
			result = await RunProgram(process, cancellationToken).ConfigureAwait(false);
		}
		catch (Win32Exception exception)
		{
			// The runner throws this for the start only
			throw Refuse($"The program of the command '{name}' cannot be started (system error {exception.NativeErrorCode}).");
		}
		catch (ProcessNotEndedException exception)
		{
			// It runs on, so the failure must not invite a second run
			throw Refuse($"The program of the command '{name}' could not be ended and may still be running (process {exception.ProcessId}).");
		}

		if (result.TimedOut)
		{
			throw Refuse($"The command '{name}' ran longer than {timeout} and was ended.");
		}

		if (request.FailOnExitCode && !successExitCodes.Contains(result.ExitCode))
		{
			// The standard error stays out: it can hold secrets, and a failure is kept in the history
			throw Refuse($"The command '{name}' ended with exit code {result.ExitCode}.");
		}

		return new ScriptRunResultV1(result.ExitCode, result.StandardOutput, result.StandardError, result.Truncated, result.Duration);
	}

	[LoggerMessage(EventId = 2202, Level = LogLevel.Warning, Message = "The Script command '{Command}' lets a request set {Variable}, which can change what its program loads or runs.")]
	internal static partial void LogRiskyVariable(ILogger logger, string command, string variable);

	[LoggerMessage(EventId = 2201, Level = LogLevel.Warning, Message = "{Step} failed: {Error}")]
	private static partial void LogFailedStep(ILogger logger, string step, string error);
}
