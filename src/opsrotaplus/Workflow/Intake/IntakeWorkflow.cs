// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Alerts;
using GoldBull.Workflow;
using GoldBull.Workflow.Attributes;
using GoldBull.Workflow.Engine.Exceptions;

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// Turns one delivery of a monitoring system into alerts.
/// </summary>
/// <remarks>
/// The sender has its answer before the run starts and may never send again. So a run that cannot apply the delivery
/// opens an alert in the assignment group for failures, and then fails, so that a redelivery starts another run.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow engine creates it.")]
[Workflow(Name = IntakeNames.INTAKE_WORKFLOW, Version = IntakeNames.VERSION, Label = "Take in an alert delivery",
	Description = "Opens, updates and resolves alerts from a delivery of a monitoring system.", ConnectionsMarked = true)]
internal sealed class IntakeWorkflow : WorkflowBase<IntakeInputV1, IntakeResultV1>
{
	// About eight minutes of waits, so that an outage of the store does not lose a delivery.
	private static readonly StepRetryPolicy _intakeRetry = new(TimeSpan.FromSeconds(5), 12)
	{
		BackoffCoefficient = 2,
		MaxRetryInterval = TimeSpan.FromMinutes(1),

		// What is wrong with the delivery or the settings stays wrong.
		ShouldRetry = static failure => Reason(failure) == IntakeFailureReasonV1.Failed,
	};

	// No practical attempt limit: a run that gave up would leave a lost delivery that nobody knows of.
	private static readonly StepRetryPolicy _reportRetry = new(TimeSpan.FromSeconds(5), int.MaxValue)
	{
		BackoffCoefficient = 2,
		MaxRetryInterval = TimeSpan.FromMinutes(5),
	};

	/// <inheritdoc/>
	protected override async Task<IntakeResultV1> ExecuteAsync(WorkflowRunContext context, IntakeInputV1 input)
	{
		IOpsRotaPlusIntakeSteps steps = context.CreateClient<IOpsRotaPlusIntakeSteps>(new StepCallOptions { Retry = _intakeRetry });
		IntakeFailureReasonV1 reason;

		try
		{
			ParseAlertResultV1 parsed = await steps.ParseAlertAsync(new ParseAlertRequestV1(input.Hook, input.Body)).ConfigureAwait(true);
			ApplyAlertResultV1 applied = await steps.ApplyAlertAsync(new ApplyAlertRequestV1(input.Hook, parsed.Routes)).ConfigureAwait(true);

			return new IntakeResultV1(applied.Opened, applied.Updated, applied.Resolved, applied.Ignored);
		}
		catch (StepFailedException failure)
		{
			reason = Reason(failure);
		}

		await context.CreateClient<IOpsRotaPlusIntakeSteps>(new StepCallOptions { Retry = _reportRetry })
			.ReportIntakeFailureAsync(new ReportIntakeFailureRequestV1(input.Hook, reason, DateOnly.FromDateTime(context.CurrentUtcDateTime)))
			.ConfigureAwait(true);

		throw new IntakeFailedException($"A delivery of hook {input.Hook} was not applied ({reason}).");
	}

	private static IntakeFailureReasonV1 Reason(Exception failure)
		=> (failure as StepFailedException)?.FailureDetails switch
		{
			{ } details when details.IsCausedBy<AlertParseException>() => IntakeFailureReasonV1.Unreadable,
			{ } details when details.IsCausedBy<IntakeUnconfiguredException>() => IntakeFailureReasonV1.Unconfigured,
			{ } details when details.IsCausedBy<IntakeUnroutableException>() => IntakeFailureReasonV1.Unroutable,
			_ => IntakeFailureReasonV1.Failed,
		};
}
