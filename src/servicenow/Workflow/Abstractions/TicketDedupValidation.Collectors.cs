// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Workflow.Planning;

namespace GoldBull.ServiceNow.Workflow;

public static partial class TicketDedupValidation
{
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
}
