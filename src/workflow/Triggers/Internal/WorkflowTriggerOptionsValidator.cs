// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers.Internal;

/// <summary>Refuses a subscription that cannot work, so that the host fails when it starts.</summary>
/// <param name="engine">The engine that has to parse the expressions.</param>
internal sealed class WorkflowTriggerOptionsValidator(IJmesPathEngine engine) : IValidateOptions<WorkflowTriggerOptions>
{
	// Leaves room in an instance id for the prefix, the SHA-256 of the key and the attempt number.
	private const int MAX_NAME_LENGTH = 100;

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, WorkflowTriggerOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		List<string> failures = [];
		void Require(bool condition, string failure)
		{
			if (!condition)
			{
				failures.Add($"Workflow trigger '{name}': {failure}");
			}
		}

		Require(
			name is { Length: <= MAX_NAME_LENGTH } && InstanceIdRule.TryValidate(name, "name", out _) && !name.Contains(':', StringComparison.Ordinal),
			"the name must be 1 to 100 characters that an instance id may hold, without ':'.");
		Require(Enum.IsDefined(options.Action), "Action must be Start or RaiseEvent.");
		Require(!string.IsNullOrWhiteSpace(options.WorkflowName), "WorkflowName is required.");
		Require(
			options.WorkflowName is not (WorkflowNamePatterns.EVENT_RELAY_WORKFLOW_NAME or WorkflowNamePatterns.ENTITY_CALL_WORKFLOW_NAME),
			"WorkflowName must not be a built-in engine workflow.");

		Require(
			options.FairnessKey is not { Length: > WorkflowLimitConstants.MAX_FAIRNESS_KEY_LENGTH },
			"FairnessKey must be at most 200 characters.");

		if (options.Action == WorkflowTriggerAction.RaiseEvent)
		{
			Require(!string.IsNullOrWhiteSpace(options.EventName), "EventName is required for RaiseEvent.");
			Require(options.InstanceIdExpression is not null, "InstanceIdExpression is required for RaiseEvent.");
		}
		else
		{
			// Most likely the action was forgotten, and every message would start a workflow instead.
			Require(options.EventName is null, "EventName is only for RaiseEvent.");
		}

		foreach ((string setting, string? expression) in new (string, string?)[]
		{
			(nameof(options.Filter), options.Filter),
			(nameof(options.MessageKeyExpression), options.MessageKeyExpression),
			(nameof(options.InstanceIdExpression), options.InstanceIdExpression),
			(nameof(options.Input), options.Input),
		})
		{
			Require(expression is null || engine.TryParse(expression, out _, out _), $"{setting} is not a valid JMESPath expression.");
		}

		Require(options.HeaderAllowList.All(static header => !string.IsNullOrWhiteSpace(header)), "HeaderAllowList must hold header names.");
		Require(options.MaxBodyBytes > 0, "MaxBodyBytes must be above zero.");
		Require(options.MaxConcurrency > 0, "MaxConcurrency must be above zero.");
		Require(options.MaxDispatchAttempts > 0, "MaxDispatchAttempts must be above zero.");
		Require(options.MissingTargetRetry >= TimeSpan.Zero, "MissingTargetRetry must not be negative.");
		Require(options.Backoff.InitialDelay > TimeSpan.Zero, "Backoff.InitialDelay must be above zero.");
		Require(options.Backoff.MaxDelay >= options.Backoff.InitialDelay, "Backoff.MaxDelay must not be below Backoff.InitialDelay.");

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
