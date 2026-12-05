// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Platform;

/// <summary>A batch to import.</summary>
internal sealed record ImportInput : BaseInput
{
	/// <summary>Gets the batch.</summary>
	public required string BatchId { get; init; }
}

/// <summary>An imported batch.</summary>
internal sealed record ImportResult : BaseResult
{
	/// <summary>Gets the batch.</summary>
	public required string BatchId { get; init; }

	/// <summary>Gets the number of records.</summary>
	public required int Records { get; init; }
}

/// <summary>
/// An import that fails on its last step the first time. Rewind it to run the failed step again, or run it again from
/// an earlier step: either way it completes. It names no sub-workflow instance ids, which would rule out a run again.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class PoisonedImportWorkflow : WorkflowBase<ImportInput, ImportResult>
{
	/// <summary>The workflow's name.</summary>
	public const string NAME = "PoisonedImport";

	/// <inheritdoc/>
	protected override async Task<ImportResult> ExecuteAsync(WorkflowRunContext context, ImportInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		IReconciliationSteps import = context.CreateClient<IReconciliationSteps>();

		int records = await import.ReadBatchAsync(input.BatchId).ConfigureAwait(true);
		await import.ValidateAsync(input.BatchId).ConfigureAwait(true);
		await import.LoadRecordsAsync(input.BatchId).ConfigureAwait(true);

		return new ImportResult { BatchId = input.BatchId, Records = records };
	}
}
