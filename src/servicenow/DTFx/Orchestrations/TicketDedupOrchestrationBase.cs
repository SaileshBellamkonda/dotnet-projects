// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

namespace GoldBull.ServiceNow.DTFx.Orchestrations;

/// <summary>
/// Provides the abstract ticket-dedup orchestration for the standard input, <see cref="TicketDedupInputV1"/>.
/// </summary>
/// <remarks>
/// <para>
/// This is the type to derive from when the only thing to change is how duplicates are resolved. To carry extra input, such as an import staging table, derive from
/// <see cref="TicketDedupOrchestrationBase{TInput}"/> with an input type that extends <see cref="TicketDedupInputV1"/>.
/// </para>
/// <para>
/// The class carries no <c>[Orchestration]</c> attribute, so it is never registered by itself. A derived class takes its own name and version and is registered with
/// <see cref="ServiceNowDTFxDurableTaskWorkerBuilderExtensions.AddITSMTicketDedupOrchestration{TOrchestration}"/>.
/// </para>
/// </remarks>
/// <seealso cref="TicketDedupOrchestrationBase{TInput}"/>
public abstract class TicketDedupOrchestrationBase : TicketDedupOrchestrationBase<TicketDedupInputV1>
{
	/// <summary>
	/// Initializes a new instance of the <see cref="TicketDedupOrchestrationBase"/> class.
	/// </summary>
	/// <param name="ruleEngine">The JsonLogic engine that validates the comparison rule of the input; register it with <see cref="JsonLogicServiceCollectionExtensions.AddJsonLogic"/>, and a derived class forwards the one it is given.</param>
	/// <exception cref="ArgumentNullException"><paramref name="ruleEngine"/> is <see langword="null"/>.</exception>
	protected TicketDedupOrchestrationBase(IJsonLogicEngine ruleEngine)
		: base(ruleEngine)
	{
	}
}

/// <summary>
/// Provides the abstract ticket-dedup orchestration: it finds duplicate tickets within one assignment group, or across several in order, and resolves them.
/// </summary>
/// <typeparam name="TInput">The input type, <see cref="TicketDedupInputV1"/> or a type derived from it that carries extra input for an overridden resolution.</typeparam>
/// <remarks>
/// <para>
/// The flow is: validate the input (an invalid input faults the orchestration before any activity runs), find duplicates with <see cref="ITicketDedupActivities.FindDuplicatesV1Async"/> (read-only,
/// retried by <see cref="TicketDedupInputV1.Retry"/>), then, unless <see cref="TicketDedupInputV1.DryRun"/> is set, resolve every duplicate with <see cref="ResolveDuplicatesAsync"/>. The first
/// two steps are fixed; the resolution is the extension point, because teams update tickets in different ways, for example through the ServiceNow Table API or through its Import API.
/// </para>
/// <para>
/// A run never faults on a product or activity failure. A failed find ends as a result with <see cref="TicketDedupResultV1.Succeeded"/> set to <see langword="false"/> and
/// <see cref="ServiceNowDTFxConstants.ERROR_FIND_FAILED"/>. A find that was cut short, by the ticket limit of a group or by the comparison budget, returns what it found with
/// <see cref="ServiceNowDTFxConstants.ERROR_FIND_TRUNCATED"/> and resolves nothing, because a partial match could close the wrong tickets. A resolution in which any ticket ended as
/// <see cref="TicketResolveStatus.Failed"/> sets <see cref="TicketDedupResultV1.Succeeded"/> to <see langword="false"/> and the code to <see cref="ServiceNowDTFxConstants.ERROR_RESOLVE_FAILED"/>, and the
/// result still lists every outcome in <see cref="TicketDedupResultV1.Resolutions"/>, so a partial failure is visible and tickets that were closed are not lost from the report.
/// The only failure that faults the orchestration is an invalid input, which is thrown as an <see cref="ArgumentException"/> before any activity is scheduled.
/// </para>
/// <para>
/// The class carries no <c>[Orchestration]</c> attribute. Derive a class, give it one with its own name and version, and register it with
/// <see cref="ServiceNowDTFxDurableTaskWorkerBuilderExtensions.AddITSMTicketDedupOrchestration{TOrchestration}"/>. Keep the old version registered while instances of it are still running.
/// </para>
/// </remarks>
/// <seealso cref="TicketDedupOrchestrationBase"/>
/// <seealso cref="TicketDedupInputV1"/>
/// <seealso cref="TicketDedupResultV1"/>
public abstract class TicketDedupOrchestrationBase<TInput> : OrchestrationBase<TInput, TicketDedupResultV1>
	where TInput : TicketDedupInputV1
{
	private readonly IJsonLogicEngine _ruleEngine;

	/// <summary>The start of the message of a ticket whose batch failed as a whole; the cause of the failure follows it.</summary>
	private const string BATCH_FAILED_PREFIX = "The resolve activity failed, so the outcome of this ticket is unknown and it may already have been resolved: ";

	/// <summary>
	/// Initializes a new instance of the <see cref="TicketDedupOrchestrationBase{TInput}"/> class.
	/// </summary>
	/// <param name="ruleEngine">The JsonLogic engine that validates the comparison rule of the input; register it with <see cref="JsonLogicServiceCollectionExtensions.AddJsonLogic"/>, and a derived class forwards the one it is given.</param>
	/// <exception cref="ArgumentNullException"><paramref name="ruleEngine"/> is <see langword="null"/>.</exception>
	protected TicketDedupOrchestrationBase(IJsonLogicEngine ruleEngine)
	{
		ArgumentNullException.ThrowIfNull(ruleEngine);
		_ruleEngine = ruleEngine;
	}

	/// <inheritdoc/>
	protected sealed override async Task<TicketDedupResultV1> ExecuteAsync(EOrchestrationContext context, TInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		// An invalid input faults the orchestration here, before any activity is scheduled: it cannot succeed on a retry.
		// Every problem is reported at once. The resolution hook runs only on an input that is otherwise valid, so an override never sees input it cannot make sense of.
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateInputAll(input, _ruleEngine);
		if (errors.Count == 0 && !input.DryRun && ValidateResolution(input) is { } resolutionError)
		{
			errors = [resolutionError];
		}

		TicketDedupOrchestrationSupport.Require(errors, nameof(input));

		TicketDedupScope scope = TicketDedupScopes.Resolve(input.Scope, input.AssignmentGroups.Count);

		TicketDuplicateFindResultV1? found;
		try
		{
			ITicketDedupActivities finder = CreateFindActivities(context, input);
			found = await finder.FindDuplicatesV1Async(input.ToFindRequest()).ConfigureAwait(true);
		}
		catch (DurableTaskFailedException exception)
		{
			return new TicketDedupResultV1(false, scope)
			{
				DryRun = input.DryRun,
				ErrorCode = ServiceNowDTFxConstants.ERROR_FIND_FAILED,
				Error = TicketDedupOrchestrationSupport.Describe(exception),
			};
		}

		if (found is null)
		{
			return new TicketDedupResultV1(false, scope)
			{
				DryRun = input.DryRun,
				ErrorCode = ServiceNowDTFxConstants.ERROR_FIND_FAILED,
				Error = "The find activity returned no result.",
			};
		}

		TicketDedupResultV1 baseResult = new(true, scope)
		{
			DryRun = input.DryRun,
			Duplicates = found.Duplicates,
			Primaries = found.Primaries,
			Groups = found.Groups,
		};

		if (found.IsTruncated())
		{
			return baseResult with
			{
				Succeeded = false,
				ErrorCode = ServiceNowDTFxConstants.ERROR_FIND_TRUNCATED,
				Error = DescribeTruncation(found),
			};
		}

		if (input.DryRun || found.Duplicates.Count == 0)
		{
			return baseResult;
		}

		IReadOnlyList<TicketResolveOutcomeV1> outcomes;
		try
		{
			outcomes = await ResolveDuplicatesAsync(context, input, found).ConfigureAwait(true) ?? [];
		}
		catch (Exception exception) when (exception is DurableTaskFailedException or SubOrchestrationFailedException)
		{
			// An override should return failed outcomes instead of throwing; this keeps one that lets a failure escape from faulting the run.
			return baseResult with
			{
				Succeeded = false,
				ErrorCode = ServiceNowDTFxConstants.ERROR_RESOLVE_FAILED,
				Error = TicketDedupOrchestrationSupport.Describe(exception),
			};
		}

		int failed = outcomes.Count(static outcome => outcome.Status == TicketResolveStatus.Failed);
		return failed == 0
			? baseResult with { Resolutions = outcomes }
			: baseResult with
			{
				Succeeded = false,
				ErrorCode = ServiceNowDTFxConstants.ERROR_RESOLVE_FAILED,
				Error = string.Create(CultureInfo.InvariantCulture, $"{failed} of {outcomes.Count} duplicate tickets could not be resolved; see Resolutions."),
				Resolutions = outcomes,
			};
	}

	/// <summary>
	/// Validates what <see cref="ResolveDuplicatesAsync"/> needs from the input, before any activity runs.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <returns>An error message, or <see langword="null"/> when the input holds what the resolution needs.</returns>
	/// <remarks>
	/// <para>
	/// The orchestration calls this only when the run is not a dry run and the rest of the input is valid (see <see cref="TicketDedupValidation.ValidateInputAll"/>), so an override never sees input it
	/// cannot make sense of. The orchestration throws an <see cref="ArgumentException"/> with the returned message, which faults the orchestration before any activity is
	/// scheduled. The default requires <see cref="TicketDedupInputV1.Resolution"/> (see <see cref="TicketDedupValidation.ValidateResolution"/>). An override that resolves differently, for
	/// example through an import staging table named by a field of a derived input, replaces this check with its own.
	/// </para>
	/// <para>
	/// Like the orchestration body, this must decide from the input alone: no clock, random numbers, identifiers, I/O, or logging.
	/// </para>
	/// </remarks>
	protected virtual string? ValidateResolution(TInput input)
	{
		ArgumentNullException.ThrowIfNull(input);
		return TicketDedupValidation.ValidateResolution(input.Resolution);
	}

	/// <summary>
	/// Resolves the duplicates a find returned, and reports what happened to each.
	/// </summary>
	/// <param name="context">The orchestration context, for creating activity clients.</param>
	/// <param name="input">The input of the run.</param>
	/// <param name="found">The completed, not truncated, find result; it holds at least one duplicate.</param>
	/// <returns>One <see cref="TicketResolveOutcomeV1"/> for each duplicate that was handled. A <see cref="TicketResolveStatus.Failed"/> outcome makes the run report a partial failure.</returns>
	/// <remarks>
	/// <para>
	/// The default creates the resolve client without retries, because it changes tickets, then sends the duplicates in batches of <see cref="TicketDedupInputV1.ResolveBatchSize"/> (raised when the
	/// run would otherwise need more than a hundred calls, which keeps the history small). Batches run one after the other, in the order of <see cref="CreateResolveItems"/>. A batch whose
	/// activity fails, or that returns no outcome for a ticket, reports those tickets as <see cref="TicketResolveStatus.Failed"/> with <see cref="ServiceNowDTFxConstants.ERROR_RESOLVE_FAILED"/>; the
	/// run goes on with the next batch.
	/// </para>
	/// <para>
	/// Override it to resolve in another way. Return failed outcomes for tickets that could not be handled instead of throwing; an exception that escapes a task failure ends the run as
	/// <see cref="ServiceNowDTFxConstants.ERROR_RESOLVE_FAILED"/> and loses the outcomes of the tickets already handled.
	/// </para>
	/// <para>
	/// An override takes the tickets to change from <see cref="CreateResolveItems"/> or <see cref="TicketDuplicateFindResultV1.Duplicates"/>, never from every entry of
	/// <see cref="TicketDuplicateFindResultV1.Primaries"/>, which with <see cref="TicketDedupScope.CrossGroup"/> or <see cref="TicketDedupScope.All"/> also holds tickets without duplicates.
	/// </para>
	/// <para>
	/// <b>Determinism.</b> This method runs inside the orchestration body, which is re-executed from the start on every replay and must take the same decisions every time. So: read time only
	/// from <c>context.CurrentUtcDateTime</c>, wait only with <c>context.CreateTimer</c>, and create identifiers only with <c>context.NewGuid</c>; never use the system clock, random numbers,
	/// thread sleeps or delays, I/O, environment variables, or mutable static state; emit no log lines or metrics (an activity carries the telemetry); await with <c>ConfigureAwait(true)</c>;
	/// catch only the task-failed and sub-orchestration-failed exceptions; and never retry a call that changes a ticket, because the orchestration cannot tell whether the first attempt
	/// applied. Every change must be idempotent in the activity, so that a retry by an operator is safe.
	/// </para>
	/// </remarks>
	/// <example>
	/// <para>
	/// A team that updates tickets through the ServiceNow Import API instead of the Table API:
	/// </para>
	/// <code language="csharp">
	/// public sealed record ImportDedupInputV1(string TicketType, IReadOnlyList&lt;string&gt; AssignmentGroups, JObject ComparisonRule, string StagingTable)
	///     : TicketDedupInputV1(TicketType, AssignmentGroups, ComparisonRule);
	///
	/// [Orchestration(Name = "Acme/ITSM/Ticket/ImportDedup", Version = "V1")]
	/// internal sealed class ImportDedupOrchestration(IJsonLogicEngine ruleEngine) : TicketDedupOrchestrationBase&lt;ImportDedupInputV1&gt;(ruleEngine)
	/// {
	///     // This resolution needs a staging table instead of the Table API fields.
	///     protected override string? ValidateResolution(ImportDedupInputV1 input)
	///         => string.IsNullOrWhiteSpace(input.StagingTable) ? "StagingTable is required." : null;
	///
	///     protected override async Task&lt;IReadOnlyList&lt;TicketResolveOutcomeV1&gt;&gt; ResolveDuplicatesAsync(
	///         EOrchestrationContext context, ImportDedupInputV1 input, TicketDuplicateFindResultV1 found)
	///     {
	///         // No retries: posting a record changes ServiceNow.
	///         IServiceNowImportApiActivities import = context.CreateClient&lt;IServiceNowImportApiActivities&gt;(input.ServiceKey);
	///         List&lt;TicketResolveOutcomeV1&gt; outcomes = [];
	///         foreach (TicketDuplicateResolveItemV1 item in CreateResolveItems(found))
	///         {
	///             try
	///             {
	///                 await import.PostV2Async(input.StagingTable, new Dictionary&lt;string, object&gt; { ["number"] = item.Duplicate.Id, ["state"] = "7" }).ConfigureAwait(true);
	///                 outcomes.Add(new(item.Duplicate.Id, item.Duplicate.Group, item.Primary.Id, TicketResolveStatus.Resolved));
	///             }
	///             catch (DurableTaskFailedException exception)
	///             {
	///                 outcomes.Add(new(item.Duplicate.Id, item.Duplicate.Group, item.Primary.Id, TicketResolveStatus.Failed) { Error = exception.Message });
	///             }
	///         }
	///
	///         return outcomes;
	///     }
	/// }
	/// </code>
	/// </example>
	protected virtual async Task<IReadOnlyList<TicketResolveOutcomeV1>> ResolveDuplicatesAsync(EOrchestrationContext context, TInput input, TicketDuplicateFindResultV1 found)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		ArgumentNullException.ThrowIfNull(found);
		TicketResolutionV1 resolution = input.Resolution ?? throw new ArgumentException("A resolution is required to resolve duplicates.", nameof(input));

		IReadOnlyList<TicketDuplicateResolveItemV1> items = CreateResolveItems(found);
		ITicketDedupActivities activities = CreateResolveActivities(context, input);
		int batchSize = TicketDedupOrchestrationSupport.EffectiveBatchSize(input.ResolveBatchSize, items.Count);

		List<TicketResolveOutcomeV1> outcomes = new(items.Count);
		foreach (TicketDuplicateResolveItemV1[] batch in items.Chunk(batchSize))
		{
			IReadOnlyList<TicketResolveOutcomeV1> batchOutcomes;
			try
			{
				TicketDuplicateResolveResultV1 result = await activities.ResolveDuplicatesV1Async(new TicketDuplicateResolveRequestV1(input.TicketType, batch, resolution)).ConfigureAwait(true);
				batchOutcomes = MatchOutcomes(batch, result?.Outcomes);
			}
			catch (DurableTaskFailedException exception)
			{
				batchOutcomes = FailAll(batch, TicketDedupOrchestrationSupport.Describe(exception));
			}

			outcomes.AddRange(batchOutcomes);
		}

		return outcomes;
	}

	/// <summary>
	/// Flattens a find result into the duplicates to resolve, in a fixed order.
	/// </summary>
	/// <param name="found">The find result.</param>
	/// <returns>
	/// One item for each duplicate, ordered by the order of its primary's group in <see cref="TicketDuplicateFindResultV1.Groups"/>, then by the primary (oldest first, as the find discovered
	/// them), then by the order of the duplicate's group, then by the duplicate as the find listed it.
	/// </returns>
	/// <remarks>
	/// The order is the same on every replay, because it follows the order of the group list and the order the serialized result enumerates its dictionaries in, which a replay reads back unchanged.
	/// A duplicate whose primary is missing from <see cref="TicketDuplicateFindResultV1.Primaries"/> keeps a primary that names only its identifier and group, so it is not dropped silently.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="found"/> is <see langword="null"/>.</exception>
	protected static IReadOnlyList<TicketDuplicateResolveItemV1> CreateResolveItems(TicketDuplicateFindResultV1 found)
	{
		ArgumentNullException.ThrowIfNull(found);

		Dictionary<string, int> order = new(StringComparer.Ordinal);
		foreach (TicketDedupGroupSummaryV1 group in found.Groups)
		{
			_ = order.TryAdd(group.Group, group.Order);
		}

		int Rank(string group) => order.GetValueOrDefault(group, int.MaxValue);

		List<TicketDuplicateResolveItemV1> items = [];
		foreach ((string primaryGroup, Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>> byPrimary) in found.Duplicates.OrderBy(pair => Rank(pair.Key)).ThenBy(static pair => pair.Key, StringComparer.Ordinal))
		{
			foreach ((string primaryId, Dictionary<string, IReadOnlyList<TicketRecordV1>> byGroup) in byPrimary)
			{
				TicketRecordV1 primary = found.Primaries.TryGetValue(primaryId, out TicketRecordV1? known) ? known : new TicketRecordV1(primaryId, string.Empty, primaryGroup);
				foreach ((string _, IReadOnlyList<TicketRecordV1> duplicates) in byGroup.OrderBy(pair => Rank(pair.Key)).ThenBy(static pair => pair.Key, StringComparer.Ordinal))
				{
					foreach (TicketRecordV1 duplicate in duplicates)
					{
						items.Add(new TicketDuplicateResolveItemV1(duplicate, primary));
					}
				}
			}
		}

		return items;
	}

	/// <summary>
	/// Creates the client for the resolve activity, which an orchestration never retries because it changes tickets.
	/// </summary>
	/// <param name="context">The orchestration context.</param>
	/// <param name="input">The input; its <see cref="TicketDedupInputV1.ServiceKey"/> selects the ITSM instance.</param>
	/// <returns>The activity client.</returns>
	protected static ITicketDedupActivities CreateResolveActivities(EOrchestrationContext context, TInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		return context.CreateClient<ITicketDedupActivities>(input.ServiceKey);
	}

	/// <summary>
	/// Creates the client for the find activity, which only reads, so a transient failure is retried by <see cref="TicketDedupInputV1.Retry"/>.
	/// </summary>
	private static ITicketDedupActivities CreateFindActivities(EOrchestrationContext context, TInput input)
	{
		RetryOptions? options = TicketDedupOrchestrationSupport.CreateRetryOptions(input.Retry);
		return options is null
			? context.CreateClient<ITicketDedupActivities>(input.ServiceKey)
			: context.CreateRetryableClient<ITicketDedupActivities>(options, input.ServiceKey);
	}

	/// <summary>
	/// Pairs each ticket of a batch with the outcome the activity reported for it, in the order of the batch.
	/// </summary>
	private static List<TicketResolveOutcomeV1> MatchOutcomes(TicketDuplicateResolveItemV1[] batch, IReadOnlyList<TicketResolveOutcomeV1>? reported)
	{
		Dictionary<string, TicketResolveOutcomeV1> byId = new(StringComparer.Ordinal);
		foreach (TicketResolveOutcomeV1 outcome in reported ?? [])
		{
			_ = byId.TryAdd(outcome.Id, outcome);
		}

		List<TicketResolveOutcomeV1> matched = new(batch.Length);
		foreach (TicketDuplicateResolveItemV1 item in batch)
		{
			matched.Add(byId.TryGetValue(item.Duplicate.Id, out TicketResolveOutcomeV1? outcome)
				? outcome
				: Failed(item, "The resolve activity returned no outcome for this ticket."));
		}

		return matched;
	}

	/// <summary>
	/// Reports every ticket of a batch as failed with the same message. The activity failed as a whole (its call timed out, say), so what happened to each ticket is unknown: the activity may have
	/// resolved some of them before it failed, and the message says so.
	/// </summary>
	private static List<TicketResolveOutcomeV1> FailAll(TicketDuplicateResolveItemV1[] batch, string message)
	{
		string described = string.Concat(BATCH_FAILED_PREFIX, message);
		return [.. batch.Select(item => Failed(item, described))];
	}

	private static TicketResolveOutcomeV1 Failed(TicketDuplicateResolveItemV1 item, string message)
		=> new(item.Duplicate.Id, item.Duplicate.Group, item.Primary.Id, TicketResolveStatus.Failed)
		{
			ErrorCode = ServiceNowDTFxConstants.ERROR_RESOLVE_FAILED,
			Error = TicketDedupOrchestrationSupport.Bound(message),
		};

	/// <summary>
	/// Describes why a find was cut short, naming the groups that hit their ticket limit.
	/// </summary>
	private static string DescribeTruncation(TicketDuplicateFindResultV1 found)
	{
		string[] groups = [.. found.Groups.Where(static group => group.Truncated).Select(static group => group.Group)];
		string byGroup = groups.Length == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"The assignment groups {string.Join(", ", groups)} hold more tickets than MaxTicketsPerGroup. ");
		string byBudget = found.ComparisonsTruncated ? string.Create(CultureInfo.InvariantCulture, $"The comparison budget was used up after {found.Comparisons} comparisons. ") : string.Empty;
		return TicketDedupOrchestrationSupport.Bound(string.Create(CultureInfo.InvariantCulture, $"{byGroup}{byBudget}The duplicates found so far are returned, and nothing was resolved: narrow the filter or use ExactMatchFields.").Trim());
	}
}
