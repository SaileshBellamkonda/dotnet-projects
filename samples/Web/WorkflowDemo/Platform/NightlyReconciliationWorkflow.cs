// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Platform;

/// <summary>The run of one night, and how the ones after it go.</summary>
internal sealed record ReconciliationInput : BaseInput
{
	/// <summary>Gets which night this execution does.</summary>
	public int Night { get; init; } = 1;

	/// <summary>Gets after which night it stops; zero means never.</summary>
	public int Nights { get; init; }

	/// <summary>Gets the wait between two nights.</summary>
	public int IntervalSeconds { get; init; } = 3600;

	/// <summary>Gets how long one execution may take, the wait included.</summary>
	public int DeadlineSeconds { get; init; } = 7200;
}

/// <summary>What the last night found.</summary>
internal sealed record ReconciliationResult : BaseResult
{
	/// <summary>Gets the night.</summary>
	public required int Night { get; init; }

	/// <summary>Gets the report.</summary>
	public required string Report { get; init; }
}

/// <summary>
/// Compares orders with payments, night after night. It shows steps run side by side, a deadline for an execution,
/// <see cref="WorkflowRunContext.GetVersion"/> around a changed part, and continue-as-new, which starts each night with
/// an empty history.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class NightlyReconciliationWorkflow : WorkflowBase<ReconciliationInput, ReconciliationResult>
{
	/// <summary>The workflow's name.</summary>
	public const string NAME = "NightlyReconciliation";

	private string _stage = "counting";

	/// <inheritdoc/>
	protected override async Task<ReconciliationResult> ExecuteAsync(WorkflowRunContext context, ReconciliationInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		context.SetDeadline(context.CurrentUtcDateTime.AddSeconds(input.DeadlineSeconds));

		IReconciliationSteps books = context.CreateClient<IReconciliationSteps>();
		Task<int> orders = books.CountOrdersAsync(input.Night);
		Task<int> payments = books.CountPaymentsAsync(input.Night);
		await Task.WhenAll(orders, payments).ConfigureAwait(true);
		int difference = await orders.ConfigureAwait(true) - await payments.ConfigureAwait(true);

		// An execution that started before the report was a step keeps doing what its history says.
		string report = context.GetVersion("report-as-a-step", "2") == "2"
			? await books.ReportAsync(difference).ConfigureAwait(true)
			: FormattableString.Invariant($"difference: {difference}");

		_stage = "waiting for the next night";
		await context.CreateTimer(context.CurrentUtcDateTime.AddSeconds(input.IntervalSeconds), true).ConfigureAwait(true);

		if (input.Nights == 0 || input.Night < input.Nights)
		{
			context.ContinueAsNew(input with { Night = input.Night + 1 });
		}

		// Ignored when the execution continued as a new one.
		return new ReconciliationResult { Night = input.Night, Report = report };
	}

	/// <inheritdoc/>
	protected override object? OnGetStatus() => _stage;
}
