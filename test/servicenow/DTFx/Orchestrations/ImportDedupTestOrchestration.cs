// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx.Orchestrations;

/// <summary>
/// The input of <see cref="ImportDedupTestOrchestration"/>: the standard input plus the staging table an import-style resolution posts to.
/// </summary>
/// <param name="TicketType">The ticket type.</param>
/// <param name="AssignmentGroups">The assignment groups, in order.</param>
/// <param name="ComparisonRule">The comparison rule, as a JSON object.</param>
/// <param name="StagingTable">The staging table to post to.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "The type crosses the DTFx serialization and Castle proxy boundary, which need it to be public.")]
public sealed record ImportDedupInputV1(string TicketType, IReadOnlyList<string> AssignmentGroups, JObject ComparisonRule, string StagingTable)
	: TicketDedupInputV1(TicketType, AssignmentGroups, ComparisonRule);

/// <summary>
/// The request of the test import activity.
/// </summary>
/// <param name="StagingTable">The staging table.</param>
/// <param name="TicketIds">The identifiers of the duplicates to import.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "The type crosses the DTFx serialization and Castle proxy boundary, which need it to be public.")]
public sealed record TestImportRequestV1(string StagingTable, IReadOnlyList<string> TicketIds) : BaseInput;

/// <summary>
/// The result of the test import activity.
/// </summary>
/// <param name="Imported">The number of tickets imported.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "The type crosses the DTFx serialization and Castle proxy boundary, which need it to be public.")]
public sealed record TestImportResultV1(int Imported) : BaseResult;

/// <summary>
/// A stand-in for the import activities of a product: a contract a consumer's orchestration calls instead of the resolve activity.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "The type crosses the DTFx serialization and Castle proxy boundary, which need it to be public.")]
public interface ITestImportActivities
{
	/// <summary>
	/// Imports the given tickets into a staging table.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>The result.</returns>
	[Activity(Name = "Test/ITSM/Import", Version = "V1")]
	Task<TestImportResultV1> ImportV1Async(TestImportRequestV1 request);
}

/// <summary>
/// A fake of <see cref="ITestImportActivities"/> that records its requests.
/// </summary>
internal sealed class FakeImportActivities : ITestImportActivities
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
	public Task<TestImportResultV1> ImportV1Async(TestImportRequestV1 request)
	{
		lock (_gate)
		{
			_requests.Add(request);
		}

		return Task.FromResult(new TestImportResultV1(request.TicketIds.Count));
	}
}

/// <summary>
/// An orchestration a consumer would write: it derives from the public base, carries its own name and version, needs a staging table instead of a resolution, and resolves the duplicates
/// through a different activity (on the ITSM instance keyed <c>import</c>) than the default.
/// </summary>
[Orchestration(Name = NAME, Version = "V1")]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed class ImportDedupTestOrchestration(IJsonLogicEngine ruleEngine) : TicketDedupOrchestrationBase<ImportDedupInputV1>(ruleEngine)
{
	/// <summary>The name of the orchestration.</summary>
	public const string NAME = "Test/ITSM/Ticket/ImportDedup";

	/// <summary>The service key of the activities the resolution posts to.</summary>
	public const string IMPORT_KEY = "import";

	/// <inheritdoc/>
	protected override string? ValidateResolution(ImportDedupInputV1 input)
		=> string.IsNullOrWhiteSpace(input.StagingTable) ? "StagingTable is required." : null;

	/// <inheritdoc/>
	protected override async Task<IReadOnlyList<TicketResolveOutcomeV1>> ResolveDuplicatesAsync(EOrchestrationContext context, ImportDedupInputV1 input, TicketDuplicateFindResultV1 found)
	{
		IReadOnlyList<TicketDuplicateResolveItemV1> items = CreateResolveItems(found);
		ITestImportActivities import = context.CreateClient<ITestImportActivities>(IMPORT_KEY);
		_ = await import.ImportV1Async(new TestImportRequestV1(input.StagingTable, [.. items.Select(static item => item.Duplicate.Id)])).ConfigureAwait(true);
		return [.. items.Select(static item => new TicketResolveOutcomeV1(item.Duplicate.Id, item.Duplicate.Group, item.Primary.Id, TicketResolveStatus.Resolved))];
	}
}
