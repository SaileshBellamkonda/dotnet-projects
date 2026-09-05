// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Workflow.Planning;

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Implements the product-independent part of the ticket-dedup steps: reading the tickets of the assignment groups through a product-specific query, finding the duplicates with the
/// comparison rule, and resolving them one by one through a product-specific update.
/// </summary>
/// <remarks>
/// <para>
/// A product adapter (ServiceNow, for one) derives from this class and supplies what only the product knows: the names of the identifier, record-identifier and ordering fields
/// (<see cref="IdField"/>, <see cref="RecordIdField"/>, <see cref="DefaultOrderField"/>), how to read one assignment group's tickets (<see cref="QueryTicketsAsync"/>), and how to update one
/// ticket (<see cref="ResolveTicketAsync"/>). Everything else is here and is the same for every product: validating the request, deciding which fields to fetch, the scope, the
/// derived fields, the matching, the comparison budget, projecting the result to the requested fields, and the per-ticket error handling of the resolution.
/// </para>
/// <para>
/// The class sits in the contracts project, not beside the workflow, so that anything that needs the contract (a client, a test double, another product adapter) gets the
/// product-independent logic without referencing the implementation project. It holds no product knowledge and no I/O of its own.
/// </para>
/// <para>
/// The <see cref="CancellationToken"/> of each step method is passed on to <see cref="QueryTicketsAsync"/> and <see cref="ResolveTicketAsync"/>, and is checked before each group is read, before each evaluation of the rule and before each
/// ticket is resolved, so a step that is cancelled (its timeout elapsed, its lease was lost, or the worker is shutting down) stops promptly with an
/// <see cref="OperationCanceledException"/>, and a cancellation of that token is never recorded as a ticket failure. An <see cref="OperationCanceledException"/> is a cancellation only while the step's
/// own token is cancelled: one the product raises while the token is not cancelled (an <see cref="HttpClient"/> whose timeout elapsed raises one) is a failure, handled like any other failure of the
/// product. A request that fails validation throws <see cref="ArgumentException"/> before any query or update. A failure of <see cref="QueryTicketsAsync"/> propagates, which fails the find step and lets the
/// workflow report it; a failure of <see cref="ResolveTicketAsync"/> is recorded for that ticket only.
/// </para>
/// </remarks>
public abstract class TicketDedupStepsBase : ITicketDedupSteps
{
	private const string NULL_BUCKET_VALUE = "\0";
	private const char BUCKET_SEPARATOR = '\u001F';

	private readonly IJsonLogicEngine _ruleEngine;

	/// <summary>
	/// Initializes a new instance of the <see cref="TicketDedupStepsBase"/> class.
	/// </summary>
	/// <param name="ruleEngine">The JsonLogic engine that parses and applies the comparison rules; its custom operators are available to them.</param>
	/// <exception cref="ArgumentNullException"><paramref name="ruleEngine"/> is <see langword="null"/>.</exception>
	protected TicketDedupStepsBase(IJsonLogicEngine ruleEngine)
	{
		ArgumentNullException.ThrowIfNull(ruleEngine);
		_ruleEngine = ruleEngine;
	}

	/// <summary>
	/// Gets the name of the field that holds the number a person sees, and that identifies a ticket in the result (for ServiceNow, <c>number</c>).
	/// </summary>
	/// <value>A field name of the product.</value>
	protected abstract string IdField { get; }

	/// <summary>
	/// Gets the name of the field that holds the product's internal identifier of a ticket, which an update needs (for ServiceNow, <c>sys_id</c>).
	/// </summary>
	/// <value>A field name of the product. It tells two copies of one ticket apart from two tickets.</value>
	protected abstract string RecordIdField { get; }

	/// <summary>
	/// Gets the name of the field the tickets of a group are ordered by when the request names none (for ServiceNow, <c>sys_created_on</c>), so that the oldest ticket is the primary.
	/// </summary>
	/// <value>A field name of the product.</value>
	protected abstract string DefaultOrderField { get; }

	/// <summary>
	/// Finds duplicates among the tickets of the assignment groups.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the duplicates by primary group, primary and duplicate group, the primaries the scope reports (see <see cref="TicketDuplicateFindResultV1.Primaries"/>), and a summary of each group.</returns>
	/// <remarks>
	/// <para>
	/// The groups are read in order, one query each, asking for one ticket more than <see cref="TicketDuplicateFindRequestV1.MaxTicketsPerGroup"/> so that a group that holds more is
	/// reported as truncated. The fields fetched are the requested ones, the fields the rule reads, <see cref="TicketDuplicateFindRequestV1.ComparisonFields"/>,
	/// <see cref="TicketDuplicateFindRequestV1.ExactMatchFields"/>, the source of each derived field, and the identifier, record-identifier and ordering fields: a field that is not fetched
	/// reads as null on both sides of a pair, and two nulls are equal. The result carries the requested fields only, plus the identifiers and the group.
	/// </para>
	/// <para>
	/// A ticket that an earlier group already holds is kept in the earlier group. A ticket whose derived field is empty and has <see cref="TicketDerivedFieldV1.SkipIfEmpty"/> is
	/// left out of the matching and counted in <see cref="TicketDedupGroupSummaryV1.Skipped"/>.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter, which is passed to <see cref="QueryTicketsAsync"/> and checked before each group is read
	/// and before each evaluation of the rule. An <see cref="OperationCanceledException"/> that <see cref="QueryTicketsAsync"/> throws while <paramref name="cancellationToken"/> is not cancelled (an
	/// <see cref="HttpClient"/> timeout) is not a cancellation of the step: it is rethrown as a <see cref="TimeoutException"/>, so that the engine classifies the failure as transient.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The request is not valid (see <see cref="TicketDedupValidation.ValidateFindRequestAll(TicketDuplicateFindRequestV1, IJsonLogicEngine)"/>); the message lists the problems found, separated by <c>"; "</c>.</exception>
	/// <exception cref="InvalidOperationException">The product returned a ticket without an identifier, or the comparison rule cannot be evaluated for a pair of tickets.</exception>
	/// <exception cref="TimeoutException">The product cancelled a query although <paramref name="cancellationToken"/> was not cancelled; the exception it threw is the inner exception.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	public async Task<TicketDuplicateFindResultV1> FindDuplicatesV1Async(TicketDuplicateFindRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		// The validation parses the rule, and hands it back so that it is parsed once.
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateFindRequestWithRule(request, _ruleEngine, out TicketComparisonRule? rule);
		if (errors.Count > 0 || rule is null)
		{
			throw new ArgumentException(TicketDedupValidation.Join(errors), nameof(request));
		}

		string idField = RequireName(IdField, nameof(IdField));
		string recordIdField = RequireName(RecordIdField, nameof(RecordIdField));
		string orderField = request.OrderBy ?? RequireName(DefaultOrderField, nameof(DefaultOrderField));
		TicketDedupScope scope = TicketDedupScopes.Resolve(request.Scope, request.AssignmentGroups.Count);
		IReadOnlyList<string> fetchFields = CreateFetchSet(request, rule.Analysis, idField, recordIdField, orderField);

		List<TicketMatchGroup> groups = new(request.AssignmentGroups.Count);
		List<(int Fetched, bool Truncated, int Skipped)> facts = new(request.AssignmentGroups.Count);
		HashSet<string> held = new(StringComparer.Ordinal);
		for (int order = 0; order < request.AssignmentGroups.Count; order++)
		{
			cancellationToken.ThrowIfCancellationRequested();

			string group = request.AssignmentGroups[order];
			TicketQuery query = new(request.TicketType, group, fetchFields, request.MaxTicketsPerGroup + 1)
			{
				Filter = request.TicketFilter,
				OrderBy = orderField,
				OrderDescending = request.OrderDescending,
				UseDisplayValues = request.UseDisplayValues,
			};

			IReadOnlyList<IReadOnlyDictionary<string, string?>>? returned;
			try
			{
				returned = await QueryTicketsAsync(query, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
			{
				// Not a cancellation of this step: the product gave up by itself (an HttpClient timeout surfaces as a TaskCanceledException). As an
				// OperationCanceledException the engine would record it as a Canceled failure; a TimeoutException is the transient failure it is.
				throw new TimeoutException("The ticket query was cancelled by the product although the step was not cancelled; it is treated as a timeout.", exception);
			}

			IReadOnlyList<IReadOnlyDictionary<string, string?>> rows = returned
				?? throw new InvalidOperationException("The ticket query returned no result; it must return a list, which may be empty.");
			int fetched = Math.Min(rows.Count, request.MaxTicketsPerGroup);

			List<TicketMatchEntry> entries = new(fetched);
			int skipped = 0;
			for (int index = 0; index < fetched; index++)
			{
				IReadOnlyDictionary<string, string?> row = rows[index];
				string id = RequireValue(row, idField);
				string recordId = RequireValue(row, recordIdField);
				if (!held.Add(recordId))
				{
					// The same ticket again: an earlier group holds it (or the query listed it twice).
					continue;
				}

				TicketDerivedFields.Outcome? derived = request.DerivedFields.Count > 0 ? TicketDerivedFields.Compute(request.DerivedFields, row) : null;
				if (derived is { Skipped: true })
				{
					skipped++;
					continue;
				}

				TicketRecordV1 record = new(id, recordId, group) { Fields = Project(request.Fields, row) };
				entries.Add(new TicketMatchEntry(record, TicketRuleData.CreateTicket(fetchFields, row, derived?.Values), CreateBucket(request.ExactMatchFields, row)));
			}

			groups.Add(new TicketMatchGroup(group, entries));
			facts.Add((fetched, rows.Count > request.MaxTicketsPerGroup, skipped));
		}

		long budget = rule.Analysis.UsesTextOperators ? ServiceNowWorkflowConstants.MAX_COMPARISONS_TEXT_RULES : ServiceNowWorkflowConstants.MAX_COMPARISONS;
		TicketMatchResult result = TicketDuplicateMatcher.Match(groups, scope, budget, pair => IsDuplicate(rule.Parsed, pair), cancellationToken);

		List<TicketDedupGroupSummaryV1> summaries = new(groups.Count);
		for (int order = 0; order < groups.Count; order++)
		{
			summaries.Add(new TicketDedupGroupSummaryV1(groups[order].Group, order, facts[order].Fetched, facts[order].Truncated, result.PrimaryCounts[order], result.DuplicateCounts[order])
			{
				Skipped = facts[order].Skipped,
			});
		}

		return new TicketDuplicateFindResultV1
		{
			Duplicates = result.Duplicates,
			Primaries = result.Primaries,
			Groups = summaries,
			Comparisons = result.Comparisons,
			ComparisonsTruncated = result.Truncated,
		};
	}

	/// <summary>
	/// Resolves duplicates one by one: expands the resolution for each and has the product update the ticket.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns an outcome for each item, in the order of the request.</returns>
	/// <remarks>
	/// <para>
	/// A failure for one ticket (an exception from <see cref="ResolveTicketAsync"/>, or a failed status) is recorded as <see cref="TicketResolveStatus.Failed"/> with a bounded message and the
	/// next ticket is still processed, so one ticket cannot stop the rest or hide what happened to them. Resolution changes state, so the workflow never retries this step; resolving
	/// the same ticket twice must therefore be harmless, which is the product adapter's responsibility.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter, which is passed to <see cref="ResolveTicketAsync"/> and checked before each ticket.
	/// A cancellation of that token stops the batch and propagates; it is never recorded as a ticket's failure, and the tickets already resolved stay resolved. An
	/// <see cref="OperationCanceledException"/> that <see cref="ResolveTicketAsync"/> throws while the token is not cancelled (an <see cref="HttpClient"/> timeout) is a failure of that ticket and
	/// is recorded like one, and the batch goes on. The update may have been applied before the timeout.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The request is not valid (see <see cref="TicketDedupValidation.ValidateResolveRequestAll"/>); the message lists the problems found, separated by <c>"; "</c>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failure for one ticket, whatever its type (a transport, serialization or product error, or a timeout the product reports as a cancellation), must become that ticket's Failed outcome so that the remaining tickets are still resolved and the workflow sees what happened to each; only a cancellation of the step's own token is left to propagate.")]
	public async Task<TicketDuplicateResolveResultV1> ResolveDuplicatesV1Async(TicketDuplicateResolveRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateResolveRequestAll(request);
		if (errors.Count > 0)
		{
			throw new ArgumentException(TicketDedupValidation.Join(errors), nameof(request));
		}

		List<TicketResolveOutcomeV1> outcomes = new(request.Items.Count);
		foreach (TicketDuplicateResolveItemV1 item in request.Items)
		{
			cancellationToken.ThrowIfCancellationRequested();

			TicketResolveOutcomeV1 outcome;
			try
			{
				Dictionary<string, string> fields = TicketResolutionTemplate.ExpandAll(request.Resolution, item);
				TicketResolveStatus status = await ResolveTicketAsync(request.TicketType, item, fields, cancellationToken).ConfigureAwait(false);
				outcome = new TicketResolveOutcomeV1(item.Duplicate.Id, item.Duplicate.Group, item.Primary.Id, status)
				{
					ErrorCode = status is TicketResolveStatus.Failed ? ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED : null,
				};
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				// Only a cancelled token of the step ends the batch. An OperationCanceledException raised while it is not cancelled (an HttpClient
				// timeout) is this ticket's failure, like any other exception.
				outcome = new TicketResolveOutcomeV1(item.Duplicate.Id, item.Duplicate.Group, item.Primary.Id, TicketResolveStatus.Failed)
				{
					ErrorCode = ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED,
					Error = Describe(exception),
				};
			}

			outcomes.Add(outcome);
		}

		return new TicketDuplicateResolveResultV1(outcomes);
	}

	/// <summary>
	/// Reads the tickets of one assignment group from the product.
	/// </summary>
	/// <param name="query">What to read: the ticket type, the group, the product-native filter, the fields, the order, and the limit.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the tickets as maps of field name to value, in the requested order and at most <see cref="TicketQuery.Limit"/> of them.</returns>
	/// <remarks>
	/// <para>
	/// Every ticket must carry <see cref="IdField"/> and <see cref="RecordIdField"/>. A field that is a reference (a dotted name such as <c>cmdb_ci.name</c>) is returned under that name.
	/// Return text for every value, so that two values compare as the product shows them (display values when <see cref="TicketQuery.UseDisplayValues"/> is set).
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	protected abstract Task<IReadOnlyList<IReadOnlyDictionary<string, string?>>> QueryTicketsAsync(TicketQuery query, CancellationToken cancellationToken);

	/// <summary>
	/// Updates one duplicate in the product.
	/// </summary>
	/// <param name="ticketType">The ticket type, for example the table of the product.</param>
	/// <param name="item">The duplicate and its primary.</param>
	/// <param name="fields">The fields to set on the duplicate, with the placeholders already expanded.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see cref="TicketResolveStatus.Resolved"/> when the ticket was updated, <see cref="TicketResolveStatus.NotFound"/> when it no longer exists, or <see cref="TicketResolveStatus.Skipped"/> when the product left it as it was.</returns>
	/// <remarks>
	/// <para>
	/// Throw for any other failure; the exception becomes this ticket's <see cref="TicketResolveStatus.Failed"/> outcome and does not stop the rest. The update should be safe to repeat. This holds
	/// for a timeout too, even one the product reports as an <see cref="OperationCanceledException"/>: it is a cancellation of the step only while <paramref name="cancellationToken"/> is cancelled.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	protected abstract Task<TicketResolveStatus> ResolveTicketAsync(string ticketType, TicketDuplicateResolveItemV1 item, IReadOnlyDictionary<string, string> fields, CancellationToken cancellationToken);

	/// <summary>
	/// Decides whether a pair of tickets are duplicates.
	/// </summary>
	/// <param name="rule">The comparison rule, parsed and already validated.</param>
	/// <param name="data">The pair: <c>{ "primary": {...}, "candidate": {...}, "primaryGroup": "...", "candidateGroup": "..." }</c>, with the derived values under <c>derived</c> in each ticket.</param>
	/// <returns><see langword="true"/> when the pair are duplicates; the default is whether the rule's result is truthy.</returns>
	/// <remarks>
	/// <para>
	/// Override to decide in a different way, for example with a similarity score. The pair is shared between calls: read it, do not change it and do not keep it. It is called up to
	/// <see cref="ServiceNowWorkflowConstants.MAX_COMPARISONS"/> times in a run, so it must be fast.
	/// </para>
	/// </remarks>
	protected virtual bool IsDuplicate(JsonLogicRule rule, JsonObject data)
	{
		ArgumentNullException.ThrowIfNull(rule);
		ArgumentNullException.ThrowIfNull(data);
		return rule.IsMatch(data);
	}

	private static string RequireName(string name, string member)
		=> string.IsNullOrWhiteSpace(name) ? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The {member} of the product adapter must name a field.")) : name;

	private static string RequireValue(IReadOnlyDictionary<string, string?> row, string field)
		=> row.TryGetValue(field, out string? value) && !string.IsNullOrWhiteSpace(value)
			? value
			: throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The product returned a ticket without a value for '{field}', which every ticket must have."));

	private static string[] CreateFetchSet(TicketDuplicateFindRequestV1 request, TicketRuleAnalysis analysis, string idField, string recordIdField, string orderField)
	{
		HashSet<string> seen = new(StringComparer.Ordinal);
		List<string> fields = [];
		foreach (string field in request.Fields
			.Concat(analysis.FieldPaths)
			.Concat(request.ComparisonFields)
			.Concat(request.ExactMatchFields)
			.Concat(request.DerivedFields.Select(static derived => derived.Source))
			.Append(idField)
			.Append(recordIdField)
			.Append(orderField))
		{
			if (seen.Add(field))
			{
				fields.Add(field);
			}
		}

		return [.. fields];
	}

	private static Dictionary<string, string?> Project(IReadOnlyList<string> requested, IReadOnlyDictionary<string, string?> row)
	{
		Dictionary<string, string?> fields = new(requested.Count, StringComparer.Ordinal);
		foreach (string field in requested)
		{
			fields[field] = row.TryGetValue(field, out string? value) ? value : null;
		}

		return fields;
	}

	private static string CreateBucket(IReadOnlyList<string> exactMatchFields, IReadOnlyDictionary<string, string?> row)
	{
		if (exactMatchFields.Count == 0)
		{
			return string.Empty;
		}

		return string.Join(BUCKET_SEPARATOR, exactMatchFields.Select(field => row.TryGetValue(field, out string? value) && value is not null ? value : NULL_BUCKET_VALUE));
	}

	private static string Describe(Exception exception)
	{
		string message = exception.Message;
		int lineEnd = message.IndexOfAny(['\r', '\n']);
		if (lineEnd >= 0)
		{
			message = message[..lineEnd];
		}

		if (string.IsNullOrWhiteSpace(message))
		{
			message = exception.GetType().Name;
		}

		return message.Length > ServiceNowWorkflowConstants.MAX_ERROR_LENGTH ? message[..ServiceNowWorkflowConstants.MAX_ERROR_LENGTH] : message;
	}
}
