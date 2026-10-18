// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Integration;

/// <summary>How long <see cref="ApprovalRoundTripWorkflow"/> leaves its approval open.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via JSON deserialization when the engine dispatches a workflow declaring this as its input type.")]
internal sealed record ApprovalRoundTripInput : BaseInput
{
	/// <summary>Gets the approval's timeout, in seconds.</summary>
	public required int TimeoutSeconds { get; init; }
}

/// <summary>What <see cref="ApprovalRoundTripWorkflow"/> was told.</summary>
internal sealed record ApprovalRoundTripResult : BaseResult
{
	/// <summary>Gets what was decided.</summary>
	public required ApprovalDecision Decision { get; init; }

	/// <summary>Gets why, or <see langword="null"/> when no reason was given.</summary>
	public string? Reason { get; init; }
}

/// <summary>Asks for one approval and completes with what it was told, so that a round-trip test can read the answer from the output.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(ApprovalRoundTripWorkflow), Version = "V1")]
internal sealed class ApprovalRoundTripWorkflow : WorkflowBase<ApprovalRoundTripInput, ApprovalRoundTripResult>
{
	/// <summary>The group asked to decide.</summary>
	public const string APPROVER_GROUP = "operations";

	/// <inheritdoc/>
	protected override async Task<ApprovalRoundTripResult> ExecuteAsync(WorkflowRunContext context, ApprovalRoundTripInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		ApprovalResult result = await context
			.RequestApproval(APPROVER_GROUP, "Restart the core router.", TimeSpan.FromSeconds(input.TimeoutSeconds))
			.ConfigureAwait(true);

		return new() { Decision = result.Decision, Reason = result.Reason };
	}
}
