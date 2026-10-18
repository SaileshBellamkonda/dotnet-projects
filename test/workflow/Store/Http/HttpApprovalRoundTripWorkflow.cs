// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>How long <see cref="HttpApprovalRoundTripWorkflow"/> leaves its approval open.</summary>
internal sealed record HttpApprovalRoundTripInput : BaseInput
{
	/// <summary>Gets the approval's timeout, in seconds.</summary>
	public required int TimeoutSeconds { get; init; }
}

/// <summary>What <see cref="HttpApprovalRoundTripWorkflow"/> was told.</summary>
internal sealed record HttpApprovalRoundTripResult : BaseResult
{
	/// <summary>Gets what was decided.</summary>
	public required ApprovalDecision Decision { get; init; }

	/// <summary>Gets why, or <see langword="null"/> when no reason was given.</summary>
	public string? Reason { get; init; }
}

/// <summary>
/// Asks for one approval and completes with what it was told. Duplicates <c>Workflow.Api.Tests</c>' own
/// <c>ApprovalRoundTripWorkflow</c> for the reason <see cref="HttpRoundTripWorkflow"/> gives.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(HttpApprovalRoundTripWorkflow), Version = "V1")]
internal sealed class HttpApprovalRoundTripWorkflow : WorkflowBase<HttpApprovalRoundTripInput, HttpApprovalRoundTripResult>
{
	/// <inheritdoc/>
	protected override async Task<HttpApprovalRoundTripResult> ExecuteAsync(WorkflowRunContext context, HttpApprovalRoundTripInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		ApprovalResult result = await context
			.RequestApproval("operations", "Restart the core router.", TimeSpan.FromSeconds(input.TimeoutSeconds))
			.ConfigureAwait(true);

		return new() { Decision = result.Decision, Reason = result.Reason };
	}
}
