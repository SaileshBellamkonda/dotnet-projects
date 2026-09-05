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

	private static void CollectFindRequest(TicketDuplicateFindRequestV1 request, IJsonLogicEngine ruleEngine, ErrorCollector errors, out TicketComparisonRule? rule)
	{
		rule = null;

		errors.Add(ValidateTicketType(request.TicketType));
		bool groupsUsable = CollectGroups(request.AssignmentGroups, errors);

		bool listsPresent = request.Fields is not null && request.ComparisonFields is not null && request.ExactMatchFields is not null && request.DerivedFields is not null;
		if (!listsPresent)
		{
			errors.Add("Fields, ComparisonFields, ExactMatchFields and DerivedFields must be lists (empty when not used), not null.");
		}

		bool budgetPossible = CollectScopeAndLimits(request, groupsUsable, errors);
		CollectFilter(request.TicketFilter, errors);

		if (listsPresent)
		{
			rule = CollectFields(request, ruleEngine, errors);
		}

		if (rule is not null && budgetPossible)
		{
			errors.Add(ValidateBudget(request, rule));
		}
	}

	private static string? ValidateTicketType(string? ticketType)
	{
		if (string.IsNullOrWhiteSpace(ticketType))
		{
			return "The ticket type is required.";
		}

		return ticketType.Length > MAX_NAME_LENGTH
			? string.Create(CultureInfo.InvariantCulture, $"The ticket type is longer than {MAX_NAME_LENGTH} characters.")
			: null;
	}

	/// <summary>
	/// Checks the assignment groups.
	/// </summary>
	/// <returns><see langword="true"/> when the list is usable for the checks that count on it: present, not empty, and not over the limit. Problems with single groups do not make it unusable.</returns>
	private static bool CollectGroups(IReadOnlyList<string>? groups, ErrorCollector errors)
	{
		if (groups is null || groups.Count == 0)
		{
			errors.Add("At least one assignment group is required.");
			return false;
		}

		if (groups.Count > ServiceNowWorkflowConstants.MAX_ASSIGNMENT_GROUPS)
		{
			errors.Add(string.Create(CultureInfo.InvariantCulture, $"A run accepts at most {ServiceNowWorkflowConstants.MAX_ASSIGNMENT_GROUPS} assignment groups but {groups.Count} were given."));
			return false;
		}

		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		for (int index = 0; index < groups.Count; index++)
		{
			string? group = groups[index];
			if (string.IsNullOrWhiteSpace(group))
			{
				errors.Add(string.Create(CultureInfo.InvariantCulture, $"Assignment group #{index} is blank."));
			}
			else if (group.Length > MAX_GROUP_NAME_LENGTH)
			{
				errors.Add(string.Create(CultureInfo.InvariantCulture, $"Assignment group #{index} is longer than {MAX_GROUP_NAME_LENGTH} characters."));
			}
			else if (!seen.Add(group))
			{
				errors.Add(string.Create(CultureInfo.InvariantCulture, $"Assignment group #{index} repeats an earlier group; every group must be named once, in order."));
			}
		}

		return true;
	}

	/// <summary>
	/// Checks the scope and the size limits.
	/// </summary>
	/// <returns><see langword="true"/> when the comparison budget can be estimated: the groups are usable, the scope is defined and fits the groups, and the limits hold.</returns>
	private static bool CollectScopeAndLimits(TicketDuplicateFindRequestV1 request, bool groupsUsable, ErrorCollector errors)
	{
		bool estimable = groupsUsable;

		if (request.Scope is { } requested && !Enum.IsDefined(requested))
		{
			errors.Add("The scope is not one of WithinGroup, CrossGroup and All.");
			estimable = false;
		}
		else if (groupsUsable)
		{
			TicketDedupScope scope = TicketDedupScopes.Resolve(request.Scope, request.AssignmentGroups.Count);
			if (scope is TicketDedupScope.CrossGroup && request.AssignmentGroups.Count < 2)
			{
				errors.Add("The CrossGroup scope compares the tickets of different groups, so it needs at least two assignment groups.");
				estimable = false;
			}
		}

		if (request.MaxTicketsPerGroup < 1 || request.MaxTicketsPerGroup > ServiceNowWorkflowConstants.MAX_TICKETS_PER_GROUP)
		{
			errors.Add(string.Create(CultureInfo.InvariantCulture, $"MaxTicketsPerGroup must be between 1 and {ServiceNowWorkflowConstants.MAX_TICKETS_PER_GROUP}."));
			estimable = false;
		}
		else if (groupsUsable)
		{
			long total = (long)request.MaxTicketsPerGroup * request.AssignmentGroups.Count;
			if (total > ServiceNowWorkflowConstants.MAX_TOTAL_TICKETS)
			{
				errors.Add(string.Create(CultureInfo.InvariantCulture, $"{request.AssignmentGroups.Count} groups of up to {request.MaxTicketsPerGroup} tickets is {total} tickets, more than the {ServiceNowWorkflowConstants.MAX_TOTAL_TICKETS} one run may read; lower MaxTicketsPerGroup or name fewer groups."));
				estimable = false;
			}
		}

		return estimable;
	}

	/// <summary>
	/// Collects the errors of a ticket filter: its length and control characters.
	/// </summary>
	/// <remarks>
	/// The filter is trusted input in the syntax of the provider: it is checked for its length and for control characters only, so a value
	/// can add conditions of its own (for example with <c>^</c>). Do not build it from text that an untrusted caller controls.
	/// </remarks>
	private static void CollectFilter(string? filter, ErrorCollector errors)
	{
		if (filter is null)
		{
			return;
		}

		if (filter.Length > MAX_FILTER_LENGTH)
		{
			errors.Add(string.Create(CultureInfo.InvariantCulture, $"The ticket filter is longer than {MAX_FILTER_LENGTH} characters."));
		}

		if (filter.Any(char.IsControl))
		{
			errors.Add("The ticket filter must not contain control characters or line breaks.");
		}
	}

	/// <summary>
	/// Checks the field lists, the rule and the derived fields.
	/// </summary>
	/// <returns>The parsed rule, or <see langword="null"/> when it did not parse.</returns>
	private static TicketComparisonRule? CollectFields(TicketDuplicateFindRequestV1 request, IJsonLogicEngine ruleEngine, ErrorCollector errors)
	{
		int before = errors.Reported;

		CollectFieldList(request.Fields, "Fields", errors);
		CollectFieldList(request.ComparisonFields, "ComparisonFields", errors);
		CollectFieldList(request.ExactMatchFields, "ExactMatchFields", errors);

		if (request.OrderBy is not null)
		{
			errors.Add(CheckFieldName(request.OrderBy, "OrderBy"));
		}

		if (!TicketComparisonRule.TryCreate(request.ComparisonRule, ruleEngine, out TicketComparisonRule? rule, out string? ruleError))
		{
			// What the rule reads cannot be known, so the checks that depend on it are skipped.
			errors.Add(ruleError);
			CollectDerivedFields(request.DerivedFields, null, errors);
			return null;
		}

		foreach (string field in rule.Analysis.FieldPaths)
		{
			errors.Add(CheckFieldName(field, "The comparison rule reads the field"));
		}

		if (rule.Analysis.RequiresComparisonFields && request.ComparisonFields.Count == 0)
		{
			errors.Add("The comparison rule reads data that cannot be told from the rule alone (a var whose path is not a literal, missing, a var inside map, filter, some and the like, or a custom operator that reads the data), so ComparisonFields must name every field it reads.");
		}

		CollectDerivedFields(request.DerivedFields, rule.Analysis.DerivedNames, errors);

		// A name that is not valid, or a derived field that is not there, cannot be compared with the others.
		if (errors.Reported == before)
		{
			List<string> names = [.. request.Fields, .. request.ComparisonFields, .. request.ExactMatchFields, .. rule.Analysis.FieldPaths, .. request.DerivedFields.Select(static field => field.Source)];
			if (request.OrderBy is not null)
			{
				names.Add(request.OrderBy);
			}

			errors.Add(FindConflict(names));
		}

		return rule;
	}

	private static void CollectFieldList(IReadOnlyList<string>? fields, string label, ErrorCollector errors)
	{
		if (fields is null)
		{
			return;
		}

		if (fields.Count > ServiceNowWorkflowConstants.MAX_FIELDS)
		{
			errors.Add(string.Create(CultureInfo.InvariantCulture, $"{label} names at most {ServiceNowWorkflowConstants.MAX_FIELDS} fields but {fields.Count} were given."));
			return;
		}

		for (int index = 0; index < fields.Count; index++)
		{
			errors.Add(CheckFieldName(fields[index], label + " #" + index.ToString(CultureInfo.InvariantCulture)));
		}
	}

	private static string? CheckFieldName(string? name, string label)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return string.Create(CultureInfo.InvariantCulture, $"{label} is blank.");
		}

		if (name.Length > MAX_NAME_LENGTH || !FieldNamePattern().IsMatch(name))
		{
			return string.Create(CultureInfo.InvariantCulture, $"{label} '{Show(name)}' is not a valid field name; use letters, digits and underscores, with dots to walk into a reference field.");
		}

		return name.Split('.')[0].Equals(ServiceNowWorkflowConstants.RULE_DATA_DERIVED, StringComparison.OrdinalIgnoreCase)
			? string.Create(CultureInfo.InvariantCulture, $"{label} '{Show(name)}' starts with '{ServiceNowWorkflowConstants.RULE_DATA_DERIVED}', a name reserved for the derived fields.")
			: null;
	}

	private static string? FindConflict(List<string> names)
	{
		HashSet<string> set = new(names, StringComparer.Ordinal);
		foreach (string name in set)
		{
			string[] segments = name.Split('.');
			for (int length = 1; length < segments.Length; length++)
			{
				string prefix = string.Join('.', segments.Take(length));
				if (set.Contains(prefix))
				{
					return string.Create(CultureInfo.InvariantCulture, $"The field '{Show(prefix)}' is used both as a value and as the start of the dotted field '{Show(name)}'; a field cannot be both.");
				}
			}
		}

		return null;
	}

	/// <summary>
	/// Checks the derived fields.
	/// </summary>
	/// <param name="derived">The derived fields.</param>
	/// <param name="referenced">The derived names the rule reads, or <see langword="null"/> when the rule did not parse and they are not known.</param>
	/// <param name="errors">Receives the problems.</param>
	private static void CollectDerivedFields(IReadOnlyList<TicketDerivedFieldV1>? derived, IReadOnlySet<string>? referenced, ErrorCollector errors)
	{
		derived ??= [];
		if (derived.Count > ServiceNowWorkflowConstants.MAX_DERIVED_FIELDS)
		{
			errors.Add(string.Create(CultureInfo.InvariantCulture, $"A run accepts at most {ServiceNowWorkflowConstants.MAX_DERIVED_FIELDS} derived fields but {derived.Count} were given."));
			return;
		}

		HashSet<string> names = new(StringComparer.Ordinal);
		for (int index = 0; index < derived.Count; index++)
		{
			TicketDerivedFieldV1? field = derived[index];
			if (field is null)
			{
				errors.Add(string.Create(CultureInfo.InvariantCulture, $"Derived field #{index} is missing."));
				continue;
			}

			if (string.IsNullOrWhiteSpace(field.Name) || field.Name.Length > MAX_DERIVED_NAME_LENGTH || !IdentifierPattern().IsMatch(field.Name))
			{
				errors.Add(string.Create(CultureInfo.InvariantCulture, $"Derived field #{index} has the name '{Show(field.Name)}', which is not valid; use letters, digits and underscores, up to {MAX_DERIVED_NAME_LENGTH} characters."));
			}

			if (!names.Add(field.Name ?? string.Empty))
			{
				errors.Add(string.Create(CultureInfo.InvariantCulture, $"The derived field name '{field.Name}' is used twice."));
			}

			errors.Add(CheckFieldName(field.Source, $"The source of derived field '{field.Name}'"));
			CollectSteps(field, errors);
		}

		if (referenced is null)
		{
			return;
		}

		foreach (string name in referenced)
		{
			if (!names.Contains(name))
			{
				errors.Add(string.Create(CultureInfo.InvariantCulture, $"The comparison rule reads the derived field '{Show(name)}', which is not defined in DerivedFields."));
			}
		}
	}

	private static void CollectSteps(TicketDerivedFieldV1 field, ErrorCollector errors)
	{
		if (field.Steps is not { Count: > 0 })
		{
			errors.Add(string.Create(CultureInfo.InvariantCulture, $"Derived field '{field.Name}' needs at least one step."));
			return;
		}

		if (field.Steps.Count > ServiceNowWorkflowConstants.MAX_STEPS_PER_DERIVED_FIELD)
		{
			errors.Add(string.Create(CultureInfo.InvariantCulture, $"Derived field '{field.Name}' has {field.Steps.Count} steps; at most {ServiceNowWorkflowConstants.MAX_STEPS_PER_DERIVED_FIELD} are accepted."));
			return;
		}

		for (int step = 0; step < field.Steps.Count; step++)
		{
			TicketTextStepV1? definition = field.Steps[step];
			string? stepError = definition is null ? "the step is missing." : TicketDerivedFields.Check(definition);
			if (stepError is not null)
			{
				errors.Add(string.Create(CultureInfo.InvariantCulture, $"Derived field '{field.Name}', step #{step}: {stepError}"));
			}
		}
	}

	private static string? ValidateBudget(TicketDuplicateFindRequestV1 request, TicketComparisonRule rule)
	{
		if (request.ExactMatchFields.Count > 0)
		{
			return null;
		}

		long perGroup = request.MaxTicketsPerGroup;
		long groups = request.AssignmentGroups.Count;
		TicketDedupScope scope = TicketDedupScopes.Resolve(request.Scope, request.AssignmentGroups.Count);
		long estimate = scope switch
		{
			TicketDedupScope.WithinGroup => groups * (perGroup * (perGroup - 1) / 2),
			TicketDedupScope.CrossGroup => perGroup * perGroup * (groups * (groups - 1) / 2),
			_ => groups * perGroup * ((groups * perGroup) - 1) / 2,
		};

		long ceiling = rule.Analysis.UsesTextOperators ? ServiceNowWorkflowConstants.MAX_COMPARISONS_TEXT_RULES : ServiceNowWorkflowConstants.MAX_COMPARISONS;
		return estimate > ceiling
			? string.Create(
				CultureInfo.InvariantCulture,
				$"With {groups} group(s) of up to {perGroup} tickets and the {scope} scope the rule could be evaluated up to {estimate} times, more than the {ceiling} allowed{(rule.Analysis.UsesTextOperators ? " for a rule that applies a regular expression or a text operator, or a custom operator" : string.Empty)}. Name ExactMatchFields so that only tickets that share them are compared, lower MaxTicketsPerGroup, or name fewer groups.")
			: null;
	}

	private static void CollectResolution(TicketResolutionV1? resolution, ErrorCollector errors)
	{
		if (resolution?.Fields is not { Count: > 0 } fields)
		{
			errors.Add("A resolution is required unless DryRun is set: name the fields to set on a duplicate, for example state and close_notes.");
			return;
		}

		if (fields.Count > ServiceNowWorkflowConstants.MAX_RESOLUTION_FIELDS)
		{
			errors.Add(string.Create(CultureInfo.InvariantCulture, $"A resolution sets at most {ServiceNowWorkflowConstants.MAX_RESOLUTION_FIELDS} fields but {fields.Count} were given."));
			return;
		}

		foreach ((string name, string value) in fields)
		{
			if (string.IsNullOrWhiteSpace(name) || name.Length > MAX_NAME_LENGTH || !IdentifierPattern().IsMatch(name))
			{
				errors.Add(string.Create(CultureInfo.InvariantCulture, $"The resolution field '{Show(name)}' is not a valid field name; use letters, digits and underscores."));
			}

			if (value is null)
			{
				errors.Add(string.Create(CultureInfo.InvariantCulture, $"The resolution field '{name}' has no value."));
			}
			else if (value.Length > MAX_RESOLUTION_VALUE_LENGTH)
			{
				errors.Add(string.Create(CultureInfo.InvariantCulture, $"The resolution field '{name}' is longer than {MAX_RESOLUTION_VALUE_LENGTH} characters."));
			}
			else if (TicketResolutionTemplate.Check(value) is { } templateError)
			{
				errors.Add(string.Create(CultureInfo.InvariantCulture, $"The resolution field '{name}' is not valid: {templateError}"));
			}
		}
	}

	private static string? ValidateBatchSize(int batchSize)
		=> batchSize < 1 || batchSize > ServiceNowWorkflowConstants.MAX_RESOLVE_BATCH_SIZE
			? string.Create(CultureInfo.InvariantCulture, $"ResolveBatchSize must be between 1 and {ServiceNowWorkflowConstants.MAX_RESOLVE_BATCH_SIZE}.")
			: null;

	private static void CollectRetry(TicketRetryPolicyV1? retry, ErrorCollector errors)
	{
		if (retry is null)
		{
			return;
		}

		if (retry.MaxAttempts < 1 || retry.MaxAttempts > MAX_RETRY_ATTEMPTS)
		{
			errors.Add(string.Create(CultureInfo.InvariantCulture, $"The retry policy needs between 1 and {MAX_RETRY_ATTEMPTS} attempts."));
		}

		if (retry.FirstInterval <= TimeSpan.Zero || retry.MaxInterval <= TimeSpan.Zero)
		{
			errors.Add("The retry intervals must be positive.");
		}
		else if (retry.FirstInterval > _maxTimerSpan || retry.MaxInterval > _maxTimerSpan)
		{
			errors.Add(string.Create(CultureInfo.InvariantCulture, $"The retry intervals must not exceed {ServiceNowWorkflowConstants.MAX_TIMER_DAYS} days."));
		}

		if (!double.IsFinite(retry.BackoffCoefficient) || retry.BackoffCoefficient < 1.0)
		{
			errors.Add("The retry backoff coefficient must be a finite number of at least 1.");
		}
	}

	private static string? ValidateServiceKey(string? serviceKey)
	{
		if (serviceKey is null)
		{
			return null;
		}

		return string.IsNullOrWhiteSpace(serviceKey) || serviceKey.Length > MAX_NAME_LENGTH
			? string.Create(CultureInfo.InvariantCulture, $"ServiceKey must name an ITSM instance (at most {MAX_NAME_LENGTH} characters) or be omitted.")
			: null;
	}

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
