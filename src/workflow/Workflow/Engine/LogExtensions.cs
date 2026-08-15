// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Provides <see cref="ILogger"/> extension methods that open the logging scopes of the engine's dispatchers.
/// </summary>
internal static class LogExtensions
{
	/// <summary>
	/// Begins a logging scope carrying the instance and execution id one dispatched batch is processing.
	/// </summary>
	/// <param name="logger">The <see cref="ILogger"/> instance, or <see langword="null"/>.</param>
	/// <param name="instanceId">The workflow, step or entity instance id.</param>
	/// <param name="executionId">The execution (generation) id, or <see langword="null"/> when the caller has not resolved one yet — a step work item, for instance, carries it on its message rather than on the claim itself.</param>
	/// <param name="taskId">The task id of the step being run, or <see langword="null"/> outside a step.</param>
	/// <param name="stepName">The name of the step being run, or <see langword="null"/> outside a step.</param>
	/// <returns>An <see cref="IDisposable"/> ending the scope, or <see langword="null"/> if <paramref name="logger"/> is <see langword="null"/>.</returns>
	/// <remarks>
	/// Every engine log line otherwise carries no correlation to which instance produced it — the three dispatchers share one
	/// <see cref="ILogger"/> fanned out from the workflow worker, so without this scope, diagnosing "what happened to instance X"
	/// means grepping message text rather than filtering a structured field.
	/// </remarks>
	/// <example>
	/// <code>
	/// using (logger.DispatchScope(workItem.InstanceId, workItem.ExecutionId))
	/// {
	///     // every log line inside carries InstanceId/ExecutionId
	/// }
	/// </code>
	/// </example>
	public static IDisposable? DispatchScope(this ILogger? logger, string instanceId, string? executionId = null, int? taskId = null, string? stepName = null)
	{
		if (logger is null)
		{
			return null;
		}

		Dictionary<string, object?> state = new()
		{
			["InstanceId"] = instanceId,
			["ExecutionId"] = executionId,
		};

		// Only a step has them, and a property that is always null on the other dispatchers' lines would only be noise.
		if (taskId is not null)
		{
			state["TaskId"] = taskId;
		}

		if (stepName is not null)
		{
			state["StepName"] = stepName;
		}

		return logger.BeginScope(state);
	}
}
