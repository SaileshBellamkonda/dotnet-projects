// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Workflows;

/// <summary>
/// The input of <see cref="ImportDedupTestWorkflow"/>: the standard input plus the staging table an import-style resolution posts to.
/// </summary>
/// <param name="TicketType">The ticket type.</param>
/// <param name="AssignmentGroups">The assignment groups, in order.</param>
/// <param name="ComparisonRule">The comparison rule, as a JSON object.</param>
/// <param name="StagingTable">The staging table to post to.</param>
internal sealed record ImportDedupInputV1(string TicketType, IReadOnlyList<string> AssignmentGroups, JsonObject ComparisonRule, string StagingTable)
	: TicketDedupInputV1(TicketType, AssignmentGroups, ComparisonRule);

/// <summary>
/// The request of the test import step.
/// </summary>
/// <param name="StagingTable">The staging table.</param>
/// <param name="TicketIds">The identifiers of the duplicates to import.</param>
internal sealed record TestImportRequestV1(string StagingTable, IReadOnlyList<string> TicketIds) : BaseInput;

/// <summary>
/// The result of the test import step.
/// </summary>
/// <param name="Imported">The number of tickets imported.</param>
internal sealed record TestImportResultV1(int Imported) : BaseResult;

/// <summary>
/// A stand-in for the import steps of a product: a contract a consumer's workflow calls instead of the resolve step.
/// </summary>
internal interface ITestImportSteps
{
	/// <summary>
	/// Imports the given tickets into a staging table.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A token that cancels the step.</param>
	/// <returns>The result.</returns>
	[Step(Name = "Test/ITSM/Import", Version = "V1")]
	Task<TestImportResultV1> ImportV1Async(TestImportRequestV1 request, CancellationToken cancellationToken = default);
}

/// <summary>
/// A fake of <see cref="ITestImportSteps"/> that records its requests.
/// </summary>
internal sealed class FakeImportSteps : ITestImportSteps
{
	private readonly Lock _gate = new();
	private readonly List<TestImportRequestV1> _requests = [];

	/// <summary>
	/// Gets a snapshot of the requests received, in call order.
	/// </summary>
	/// <value>The requests.</value>
	public IReadOnlyList<TestImportRequestV1> Requests
	{
		get
		{
			lock (_gate)
			{
				return [.. _requests];
			}
		}
	}

	/// <inheritdoc/>
	public Task<TestImportResultV1> ImportV1Async(TestImportRequestV1 request, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		lock (_gate)
		{
			_requests.Add(request);
		}

		return Task.FromResult(new TestImportResultV1(request.TicketIds.Count));
	}
}

/// <summary>
/// A workflow a consumer would write: it derives from the public base, carries its own name and version, needs a staging table instead of a resolution, and resolves the duplicates
/// through a different step (on the ITSM instance keyed <c>import</c>) than the default.
/// </summary>
[Workflow(Name = NAME, Version = "V1")]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the workflow engine, so it is not actually unused.")]
internal sealed class ImportDedupTestWorkflow(IJsonLogicEngine ruleEngine) : TicketDedupWorkflowBase<ImportDedupInputV1>(ruleEngine)
{
	/// <summary>The name of the workflow.</summary>
	public const string NAME = "Test/ITSM/Ticket/ImportDedup";

	/// <summary>The service key of the steps the resolution posts to.</summary>
	public const string IMPORT_KEY = "import";

	/// <inheritdoc/>
	protected override string? ValidateResolution(ImportDedupInputV1 input)
		=> string.IsNullOrWhiteSpace(input.StagingTable) ? "StagingTable is required." : null;

	/// <inheritdoc/>
	protected override async Task<IReadOnlyList<TicketResolveOutcomeV1>> ResolveDuplicatesAsync(WorkflowRunContext context, ImportDedupInputV1 input, TicketDuplicateFindResultV1 found)
	{
		IReadOnlyList<TicketDuplicateResolveItemV1> items = CreateResolveItems(found);
		ITestImportSteps import = context.CreateClient<ITestImportSteps>(IMPORT_KEY);
		_ = await import.ImportV1Async(new TestImportRequestV1(input.StagingTable, [.. items.Select(static item => item.Duplicate.Id)])).ConfigureAwait(true);
		return [.. items.Select(static item => new TicketResolveOutcomeV1(item.Duplicate.Id, item.Duplicate.Group, item.Primary.Id, TicketResolveStatus.Resolved))];
	}
}
