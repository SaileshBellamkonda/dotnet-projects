// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Workflow.Planning;

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Validates the input of the ticket-dedup workflow and the requests of its steps before anything is scheduled or queried, so a bad input fails fast with a clear message.
/// </summary>
/// <remarks>
/// <para>
/// Every method is pure and returns messages that are safe to surface: a message names a field, an index or a limit, and never echoes the rule, a filter, a pattern or a resolution value.
/// Each check comes in two forms. <see cref="ValidateInput"/>, <see cref="ValidateFindRequest"/> and <see cref="ValidateResolveRequest"/> return the first problem, or <see langword="null"/> when the
/// value is valid. <see cref="ValidateInputAll"/>, <see cref="ValidateFindRequestAll(TicketDuplicateFindRequestV1, IJsonLogicEngine)"/> and <see cref="ValidateResolveRequestAll"/> return every problem they found
/// (at most <see cref="ServiceNowWorkflowConstants.MAX_VALIDATION_MESSAGES"/>, in the order the first-problem form would meet them), so that a caller fixes everything in one go; the list is empty when the value is valid.
/// The first-problem form is the first entry of the list form.
/// </para>
/// <para>
/// A check that depends on an earlier one is skipped when that one failed, so that a broken input is never judged by a check that cannot make sense of it: the comparison budget needs
/// a usable list of groups, valid limits and a rule that parsed; what the rule reads needs a rule that parsed; and the conflict check between field names needs every name to be valid.
/// </para>
/// <para>
/// The workflow calls <see cref="ValidateInputAll"/> (and <see cref="ValidateResolution"/> unless it is a dry run) in its body, so an invalid input faults the instance before a single
/// step runs; the steps repeat the check on their requests, so a direct call is held to the same rules.
/// </para>
/// <para>
/// The checks that matter most are the ones that keep a run from closing the wrong tickets or from running away:
/// </para>
/// <list type="bullet">
///   <item>The comparison rule must be a valid JsonLogic rule that reads only <c>primary</c>, <c>candidate</c>, <c>primaryGroup</c> and <c>candidateGroup</c>. The fields it reads are fetched even when they are not
///   requested, because a field that is missing reads as null on both sides of a pair and two nulls are equal. When the rule's fields cannot be found from the rule alone (a
///   <c>var</c> whose path is not a literal, <c>missing</c>, a <c>var</c> inside <c>map</c>, <c>some</c> and the like), <see cref="TicketDedupInputV1.ComparisonFields"/> must name them.</item>
///   <item>The worst-case number of rule evaluations is estimated from the groups, the scope and <see cref="TicketDedupInputV1.MaxTicketsPerGroup"/>. Over
///   <see cref="ServiceNowWorkflowConstants.MAX_COMPARISONS"/> (<see cref="ServiceNowWorkflowConstants.MAX_COMPARISONS_TEXT_RULES"/> when the rule applies a regular expression or a text operator) the input is
///   rejected, unless <see cref="TicketDedupInputV1.ExactMatchFields"/> narrows the comparison to tickets that share them.</item>
///   <item>Field names are plain names with dots for references; the name <c>derived</c> is reserved, and a field may not be both a value and the start of another field's dotted name.</item>
/// </list>
/// </remarks>
public static partial class TicketDedupValidation
{
	private const int MAX_NAME_LENGTH = 128;
	private const int MAX_GROUP_NAME_LENGTH = 256;
	private const int MAX_FILTER_LENGTH = 4096;
	private const int MAX_RESOLUTION_VALUE_LENGTH = 4096;
	private const int MAX_DERIVED_NAME_LENGTH = 64;
	private const int MAX_REPORTED_LENGTH = 64;
	private const int MAX_RETRY_ATTEMPTS = 20;
	private const int MAX_RESOLVE_ITEMS = ServiceNowWorkflowConstants.MAX_RESOLVE_BATCH_SIZE;
	private const string MESSAGE_SEPARATOR = "; ";
	private const string ELLIPSIS = "...";

	private static readonly TimeSpan _maxTimerSpan = TimeSpan.FromDays(ServiceNowWorkflowConstants.MAX_TIMER_DAYS);

	/// <summary>
	/// Validates the input of the ticket-dedup workflow, except the resolution, and reports the first problem.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <param name="ruleEngine">The engine that parses the comparison rule and so decides which operators it may use, or <see langword="null"/> for <see cref="JsonLogicEngine.Default"/>, which knows no custom operator.</param>
	/// <returns>An error message, or <see langword="null"/> when the input is valid.</returns>
	/// <remarks>
	/// This is the first entry of <see cref="ValidateInputAll"/>; see it for what is checked.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="input"/> is <see langword="null"/>.</exception>
	public static string? ValidateInput(TicketDedupInputV1 input, IJsonLogicEngine? ruleEngine = null)
		=> First(ValidateInputAll(input, ruleEngine));

	/// <summary>
	/// Validates the input of the ticket-dedup workflow, except the resolution, and reports every problem.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <param name="ruleEngine">The engine that parses the comparison rule and so decides which operators it may use, or <see langword="null"/> for <see cref="JsonLogicEngine.Default"/>, which knows no custom operator.</param>
	/// <returns>The problems found, at most <see cref="ServiceNowWorkflowConstants.MAX_VALIDATION_MESSAGES"/>; empty when the input is valid.</returns>
	/// <remarks>
	/// The scope is checked as the <em>effective</em> scope (<see cref="TicketDedupScopes.Resolve"/>): an explicit <see cref="TicketDedupScope.CrossGroup"/> with one group is rejected, while an
	/// explicit <see cref="TicketDedupScope.WithinGroup"/> or <see cref="TicketDedupScope.All"/> with one group is accepted. The resolution is checked separately, by
	/// <see cref="ValidateResolution"/>, because a dry run needs none.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="input"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> ValidateInputAll(TicketDedupInputV1 input, IJsonLogicEngine? ruleEngine = null)
	{
		ArgumentNullException.ThrowIfNull(input);

		ErrorCollector errors = new();
		CollectFindRequest(input.ToFindRequest(), ruleEngine ?? JsonLogicEngine.Default, errors, out _);
		errors.Add(ValidateBatchSize(input.ResolveBatchSize));
		CollectRetry(input.Retry, errors);
		errors.Add(ValidateServiceKey(input.ServiceKey));
		return errors.Messages;
	}

	/// <summary>
	/// Validates the resolution: the fields to set on a duplicate.
	/// </summary>
	/// <param name="resolution">The resolution, or <see langword="null"/> when none was given.</param>
	/// <returns>An error message, or <see langword="null"/> when the resolution is valid.</returns>
	/// <remarks>
	/// The workflow calls this only when the run is not a dry run. A resolution is required there: closing tickets is not something to leave to a default.
	/// </remarks>
	public static string? ValidateResolution(TicketResolutionV1? resolution)
	{
		ErrorCollector errors = new();
		CollectResolution(resolution, errors);
		return First(errors.Messages);
	}

	/// <summary>
	/// Validates the request of the find step and reports the first problem.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="ruleEngine">The engine that parses the comparison rule and so decides which operators it may use, or <see langword="null"/> for <see cref="JsonLogicEngine.Default"/>, which knows no custom operator.</param>
	/// <returns>An error message, or <see langword="null"/> when the request is valid.</returns>
	/// <remarks>
	/// This is the first entry of <see cref="ValidateFindRequestAll(TicketDuplicateFindRequestV1, IJsonLogicEngine)"/>.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public static string? ValidateFindRequest(TicketDuplicateFindRequestV1 request, IJsonLogicEngine? ruleEngine = null)
		=> First(ValidateFindRequestAll(request, ruleEngine));

	/// <summary>
	/// Validates the request of the find step and reports every problem.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="ruleEngine">The engine that parses the comparison rule and so decides which operators it may use, or <see langword="null"/> for <see cref="JsonLogicEngine.Default"/>, which knows no custom operator.</param>
	/// <returns>The problems found, at most <see cref="ServiceNowWorkflowConstants.MAX_VALIDATION_MESSAGES"/>; empty when the request is valid.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> ValidateFindRequestAll(TicketDuplicateFindRequestV1 request, IJsonLogicEngine? ruleEngine = null)
		=> ValidateFindRequestWithRule(request, ruleEngine ?? JsonLogicEngine.Default, out _);

	/// <summary>
	/// Validates the request of the resolve step and reports the first problem.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>An error message, or <see langword="null"/> when the request is valid.</returns>
	/// <remarks>
	/// This is the first entry of <see cref="ValidateResolveRequestAll"/>.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public static string? ValidateResolveRequest(TicketDuplicateResolveRequestV1 request)
		=> First(ValidateResolveRequestAll(request));

	/// <summary>
	/// Validates the request of the resolve step and reports every problem.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>The problems found, at most <see cref="ServiceNowWorkflowConstants.MAX_VALIDATION_MESSAGES"/>; empty when the request is valid.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> ValidateResolveRequestAll(TicketDuplicateResolveRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		ErrorCollector errors = new();
		errors.Add(ValidateTicketType(request.TicketType));

		if (request.Items is not { Count: > 0 } items)
		{
			errors.Add("At least one duplicate to resolve is required.");
		}
		else if (items.Count > MAX_RESOLVE_ITEMS)
		{
			errors.Add(string.Create(CultureInfo.InvariantCulture, $"A resolve request accepts at most {MAX_RESOLVE_ITEMS} duplicates but {items.Count} were given."));
		}
		else
		{
			for (int index = 0; index < items.Count; index++)
			{
				TicketDuplicateResolveItemV1? item = items[index];
				if (!IsIdentified(item?.Duplicate) || !IsIdentified(item?.Primary))
				{
					errors.Add(string.Create(CultureInfo.InvariantCulture, $"Item #{index} needs a duplicate and a primary, each with an id, a record id and a group."));
				}
			}
		}

		CollectResolution(request.Resolution, errors);
		return errors.Messages;
	}

	/// <summary>
	/// Joins the problems of a validation into one message that is short enough to surface.
	/// </summary>
	/// <param name="errors">The problems, as returned by a <c>Validate…All</c> method.</param>
	/// <returns>
	/// The problems separated by <c>"; "</c>, cut to <see cref="ServiceNowWorkflowConstants.MAX_ERROR_LENGTH"/> characters (ending in <c>...</c> when cut); empty when there are none. The list itself
	/// holds every problem, in full.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="errors"/> is <see langword="null"/>.</exception>
	public static string Join(IReadOnlyList<string> errors)
	{
		ArgumentNullException.ThrowIfNull(errors);

		string joined = string.Join(MESSAGE_SEPARATOR, errors);
		return joined.Length <= ServiceNowWorkflowConstants.MAX_ERROR_LENGTH
			? joined
			: string.Concat(joined.AsSpan(0, ServiceNowWorkflowConstants.MAX_ERROR_LENGTH - ELLIPSIS.Length), ELLIPSIS);
	}

	/// <summary>
	/// Validates a find request and hands back the rule it parsed, so that the step does not parse it a second time.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="rule">Receives the parsed rule, or <see langword="null"/> when the rule did not parse.</param>
	/// <param name="ruleEngine">The engine that parses the comparison rule.</param>
	/// <returns>The problems found; empty when the request is valid, in which case <paramref name="rule"/> is not <see langword="null"/>.</returns>
	internal static IReadOnlyList<string> ValidateFindRequestWithRule(TicketDuplicateFindRequestV1 request, IJsonLogicEngine ruleEngine, out TicketComparisonRule? rule)
	{
		ArgumentNullException.ThrowIfNull(request);

		ErrorCollector errors = new();
		CollectFindRequest(request, ruleEngine, errors, out rule);
		return errors.Messages;
	}

	[GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex FieldNamePattern();

	[GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex IdentifierPattern();

	private static string? First(IReadOnlyList<string> errors)
		=> errors.Count > 0 ? errors[0] : null;

	private static bool IsIdentified(TicketRecordV1? record)
		=> record is not null && !string.IsNullOrWhiteSpace(record.Id) && !string.IsNullOrWhiteSpace(record.RecordId) && !string.IsNullOrWhiteSpace(record.Group);

	private static string Show(string? text)
		=> text is null ? string.Empty : text.Length > MAX_REPORTED_LENGTH ? text[..MAX_REPORTED_LENGTH] + "..." : text;

	/// <summary>
	/// Collects the problems of one validation, up to <see cref="ServiceNowWorkflowConstants.MAX_VALIDATION_MESSAGES"/>.
	/// </summary>
	private sealed class ErrorCollector
	{
		private readonly List<string> _messages = [];

		/// <summary>
		/// Gets the problems kept, in the order they were found.
		/// </summary>
		/// <value>At most <see cref="ServiceNowWorkflowConstants.MAX_VALIDATION_MESSAGES"/> problems.</value>
		public IReadOnlyList<string> Messages => _messages;

		/// <summary>
		/// Gets how many problems were reported, including those over the limit that are not kept.
		/// </summary>
		/// <value>The count of problems reported so far.</value>
		public int Reported { get; private set; }

		/// <summary>
		/// Records a problem.
		/// </summary>
		/// <param name="message">The problem, or <see langword="null"/> when the check found none, which records nothing.</param>
		public void Add(string? message)
		{
			if (message is null)
			{
				return;
			}

			Reported++;
			if (_messages.Count < ServiceNowWorkflowConstants.MAX_VALIDATION_MESSAGES)
			{
				_messages.Add(message);
			}
		}
	}
}
