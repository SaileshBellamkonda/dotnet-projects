// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel.DataAnnotations;

namespace GoldBull.Workflow.Triggers.Internal;

/// <summary>Starts one instance for a message, under an id that a repeated message gets again.</summary>
/// <param name="engine">The engine that parses the instance id expression.</param>
internal sealed class WorkflowTriggerStartAction(IJmesPathEngine engine)
{
	/// <summary>Starts the instance of a message.</summary>
	/// <param name="client">The client of the subscription.</param>
	/// <param name="subscription">The name of the subscription.</param>
	/// <param name="options">The options of the subscription.</param>
	/// <param name="message">The parsed message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome. An error that is no answer about the message is thrown.</returns>
	public async Task<WorkflowTriggerResult> RunAsync(
		IWorkflowClient client,
		string subscription,
		WorkflowTriggerOptions options,
		WorkflowTriggerParsedMessage message,
		CancellationToken cancellationToken)
	{
		string? suffix;
		if (options.InstanceIdExpression is { } expression)
		{
			try
			{
				suffix = WorkflowTriggerMessageParser.ReadText(engine.Parse(expression).Evaluate(message.Document));
			}
			catch (JmesPathException)
			{
				return Rejected(WorkflowTriggerReasons.EXPRESSION_FAILED);
			}

			// An expression that gives no id is not replaced by the hash, and an entity address is refused as it stands.
			if (string.IsNullOrWhiteSpace(suffix) || EntityInstanceId.TryParse(suffix, out _, out _))
			{
				return Rejected(WorkflowTriggerReasons.INVALID_INSTANCE_ID);
			}
		}
		else if (!WorkflowTriggerInstanceIds.TryHash(message.Key, out suffix))
		{
			return Rejected(WorkflowTriggerReasons.INVALID_INSTANCE_ID);
		}

		string instanceId = WorkflowTriggerInstanceIds.Prefix(subscription) + suffix;
		if (!InstanceIdRule.TryValidate(instanceId, "instanceId", out _))
		{
			return Rejected(WorkflowTriggerReasons.INVALID_INSTANCE_ID);
		}

		try
		{
			// No status is named for reuse, so an instance under this id is never replaced, a failed one included.
			_ = await client.StartWorkflowAsync(
				instanceId,
				options.WorkflowName,
				options.WorkflowVersion,
				new PreSerializedPayload(message.Input),
				options.FairnessKey is { } fairnessKey ? new StartWorkflowOptions { FairnessKey = fairnessKey } : null,
				cancellationToken).ConfigureAwait(false);
			return new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted);
		}
		catch (WorkflowInstanceAlreadyExistsException)
		{
			WorkflowSnapshot? existing = await client.GetStateAsync(instanceId, executionId: null, cancellationToken).ConfigureAwait(false);
			if (existing is null)
			{
				// Purged since: the next try starts it.
				return new WorkflowTriggerResult(WorkflowTriggerOutcome.Unavailable);
			}

			return string.Equals(existing.Name, options.WorkflowName, StringComparison.Ordinal)
				? new WorkflowTriggerResult(WorkflowTriggerOutcome.Duplicate)
				: Rejected(WorkflowTriggerReasons.OTHER_WORKFLOW);
		}
		catch (Exception exception) when (exception is ArgumentException or ValidationException)
		{
			return Rejected(WorkflowTriggerReasons.START_REFUSED);
		}
	}

	private static WorkflowTriggerResult Rejected(string reason) => new(WorkflowTriggerOutcome.Rejected, reason);
}
