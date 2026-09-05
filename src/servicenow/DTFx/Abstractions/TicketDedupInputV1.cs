// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Represents the input of the <see cref="ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_NAME"/> orchestration, which finds duplicate tickets
/// inside one assignment group or across several ordered groups and, by default, resolves them.
/// </summary>
/// <param name="TicketType">
/// The kind of ticket to read, in the ITSM product's own terms: for ServiceNow, the table name, for example <c>incident</c>.
/// </param>
/// <param name="AssignmentGroups">
/// The assignment groups to read, in order. A group with a lower order is more primary: when a ticket duplicates tickets of several groups, it is
/// claimed by the first group's. At least one and at most <see cref="ServiceNowDTFxConstants.MAX_ASSIGNMENT_GROUPS"/>, each non-blank and unique ignoring case.
/// In ServiceNow, a group is named by its name or, as a 32-character hexadecimal value, by its <c>sys_id</c>.
/// </param>
/// <param name="ComparisonRule">
/// The JSON Logic rule that decides whether a ticket duplicates another, as a JSON object (a <see cref="JObject"/>, the type the Durable Task Framework serializes) whose compact JSON text is at
/// most <see cref="ServiceNowDTFxConstants.MAX_RULE_LENGTH"/> characters. Build one from JSON text with <see cref="TicketComparisonRules.Parse"/>, or from a System.Text.Json tree with
/// <see cref="TicketComparisonRules.From"/>.
/// It sees <c>{"primary": {...}, "candidate": {...}, "primaryGroup": "...", "candidateGroup": "..."}</c>, where <c>primary</c> and <c>candidate</c> hold the fields of
/// the two tickets (and, under <c>derived</c>, their <see cref="DerivedFields"/>), and is true when <c>candidate</c> duplicates <c>primary</c>.
/// </param>
/// <remarks>
/// <para>
/// The flow is: validate the input, read the tickets of each group once, compute the derived fields, walk the groups in order and compare each ticket
/// with the primaries the effective scope allows (the first match claims a ticket, and a claimed ticket never becomes a primary), and report the
/// duplicates by primary, with the primaries (across groups or all, also those without duplicates).
/// Unless <see cref="DryRun"/> is set, the duplicates are then resolved with <see cref="Resolution"/>. A run whose find
/// stopped early (a group over <see cref="MaxTicketsPerGroup"/>, or the comparison budget used up) reports what it found and resolves nothing.
/// </para>
/// <para>
/// <b>Resolution is on by default</b>, so an input must name a <see cref="Resolution"/> or set <see cref="DryRun"/>. A run does not remember earlier runs:
/// unless <see cref="TicketFilter"/> excludes tickets that are already resolved (for example <c>active=true</c> in ServiceNow), a repeat run finds them again.
/// </para>
/// <para>
/// <b>Known limitation of the rule.</b> The framework's data converter reads dates (<c>DateParseHandling.DateTime</c>), so when the input is deserialized a string literal in
/// <paramref name="ComparisonRule"/> that looks like a date is normalized to UTC ISO-8601: <c>"2026-01-01T10:00:00+05:30"</c> becomes <c>"2026-01-01T04:30:00Z"</c> and <c>"/Date(1234)/"</c> becomes an ISO
/// string. A number is read as a floating-point value, so <c>1.10</c> becomes <c>1.1</c>. No custom converter can prevent this, because the converter of the framework cannot be replaced. The activity request keeps
/// whatever the input path produced, so the rule the activity evaluates is the normalized one. Compare dates as numbers or in their normalized form, or put the literal in a field of the ticket instead of the rule.
/// </para>
/// <para>
/// A <see cref="JObject"/> compares by reference, so two inputs with equal rules are not equal as records; compare rules with <c>JToken.DeepEquals</c>. A caller that still sends the rule as an
/// escaped JSON string fails in deserialization, before any validation runs.
/// </para>
/// </remarks>
public record TicketDedupInputV1(string TicketType, IReadOnlyList<string> AssignmentGroups, JObject ComparisonRule) : BaseInput
{
	/// <summary>
	/// Gets or sets a filter on the tickets that are read, in the ITSM product's own syntax.
	/// </summary>
	/// <value>For ServiceNow, an encoded query such as <c>active=true^priority=1</c>; <see langword="null"/> for none.</value>
	/// <remarks>
	/// The filter is trusted input in the syntax of the provider: it is checked for its length and for control characters only, so a value
	/// can add conditions of its own (for example with <c>^</c>). Do not build it from text that an untrusted caller controls.
	/// </remarks>
	public string? TicketFilter { get; init; }

	/// <summary>
	/// Gets or sets the ticket fields that the result returns for every ticket it names.
	/// </summary>
	/// <value>
	/// At most <see cref="ServiceNowDTFxConstants.MAX_FIELDS"/> field names. Defaults to none, which returns only <see cref="TicketRecordV1.Id"/> and
	/// <see cref="TicketRecordV1.RecordId"/>. Fields that only the comparison needs are fetched but not returned.
	/// </value>
	public IReadOnlyList<string> Fields { get; init; } = [];

	/// <summary>
	/// Gets or sets extra ticket fields to fetch for the comparison.
	/// </summary>
	/// <value>
	/// At most <see cref="ServiceNowDTFxConstants.MAX_FIELDS"/> field names. Defaults to none. Required when the rule reads fields in a way that cannot be seen from
	/// the rule itself (a variable name computed at run time, <c>missing</c>, or a variable inside <c>some</c>, <c>map</c> and the like).
	/// </value>
	public IReadOnlyList<string> ComparisonFields { get; init; } = [];

	/// <summary>
	/// Gets or sets fields whose values must be equal for two tickets to be compared at all.
	/// </summary>
	/// <value>
	/// At most <see cref="ServiceNowDTFxConstants.MAX_FIELDS"/> field names. Defaults to none. Tickets are grouped by these values and only tickets in the same
	/// bucket are compared, which cuts the number of rule evaluations and lifts the comparison budget check.
	/// </value>
	public IReadOnlyList<string> ExactMatchFields { get; init; } = [];

	/// <summary>
	/// Gets or sets values that are computed once per ticket from a text field, for the rule to compare.
	/// </summary>
	/// <value>At most <see cref="ServiceNowDTFxConstants.MAX_DERIVED_FIELDS"/> derived fields. Defaults to none. An alternative to the text operators inside the rule, or a complement to them.</value>
	public IReadOnlyList<TicketDerivedFieldV1> DerivedFields { get; init; } = [];

	/// <summary>
	/// Gets or sets which tickets a ticket is compared with.
	/// </summary>
	/// <value>
	/// A <see cref="TicketDedupScope"/>, or <see langword="null"/> (the default) to let the number of groups decide: <see cref="TicketDedupScope.WithinGroup"/> for one
	/// group and <see cref="TicketDedupScope.CrossGroup"/> for several. See <see cref="TicketDedupScopes.Resolve"/>.
	/// </value>
	public TicketDedupScope? Scope { get; init; }

	/// <summary>
	/// Gets or sets the field that orders the tickets of each group; the first ticket in the order is the primary of its duplicates.
	/// </summary>
	/// <value>A field name, or <see langword="null"/> (the default) for the ITSM product's creation time, so that the oldest ticket is primary.</value>
	public string? OrderBy { get; init; }

	/// <summary>
	/// Gets or sets whether <see cref="OrderBy"/> sorts from the highest value down, which makes the newest ticket primary.
	/// </summary>
	/// <value><see langword="false"/> (the default) sorts ascending.</value>
	public bool OrderDescending { get; init; }

	/// <summary>
	/// Gets or sets the most tickets read from each group.
	/// </summary>
	/// <value>An integer from 1 to <see cref="ServiceNowDTFxConstants.MAX_TICKETS_PER_GROUP"/>. Defaults to <see cref="ServiceNowDTFxConstants.DEFAULT_MAX_TICKETS_PER_GROUP"/>. A group that holds more makes the find partial.</value>
	public int MaxTicketsPerGroup { get; init; } = ServiceNowDTFxConstants.DEFAULT_MAX_TICKETS_PER_GROUP;

	/// <summary>
	/// Gets or sets whether field values are read as display values (for a reference field, the name instead of the identifier).
	/// </summary>
	/// <value><see langword="false"/> (the default) reads the stored values.</value>
	public bool UseDisplayValues { get; init; }

	/// <summary>
	/// Gets or sets whether the run only reports the duplicates it finds.
	/// </summary>
	/// <value><see langword="false"/> (the default) also resolves them with <see cref="Resolution"/>; <see langword="true"/> changes no ticket.</value>
	public bool DryRun { get; init; }

	/// <summary>
	/// Gets or sets what resolving a duplicate sets on it.
	/// </summary>
	/// <value>A <see cref="TicketResolutionV1"/>. Required unless <see cref="DryRun"/> is set, or the orchestration is overridden to resolve in its own way.</value>
	public TicketResolutionV1? Resolution { get; init; }

	/// <summary>
	/// Gets or sets how many duplicates one resolve call handles.
	/// </summary>
	/// <value>An integer from 1 to <see cref="ServiceNowDTFxConstants.MAX_RESOLVE_BATCH_SIZE"/>. Defaults to <see cref="ServiceNowDTFxConstants.DEFAULT_RESOLVE_BATCH_SIZE"/>.</value>
	public int ResolveBatchSize { get; init; } = ServiceNowDTFxConstants.DEFAULT_RESOLVE_BATCH_SIZE;

	/// <summary>
	/// Gets or sets the service key that selects the ITSM instance, and so its credentials.
	/// </summary>
	/// <value>
	/// The key that the activities were registered under, or <see langword="null"/> (the default) for the unkeyed registration. It selects an instance and is not a
	/// credential; the credentials stay in the worker's configuration and never enter a DTFx input.
	/// </value>
	public string? ServiceKey { get; init; }

	/// <summary>
	/// Gets or sets the retry policy of the read-only find step.
	/// </summary>
	/// <value>A <see cref="TicketRetryPolicyV1"/>, or <see langword="null"/> for the default policy.</value>
	public TicketRetryPolicyV1? Retry { get; init; }

	/// <summary>
	/// Builds the request of the find activity from this input, with the effective scope filled in.
	/// </summary>
	/// <returns>A <see cref="TicketDuplicateFindRequestV1"/> that carries every setting that affects which tickets are read and compared.</returns>
	/// <remarks>
	/// The request leaves out what the find activity must not see: the resolution, the retry policy, and the service key. The scope is resolved with
	/// <see cref="TicketDedupScopes.Resolve"/>, so the orchestration and a direct caller of the activity agree. The rule is passed on as the same <see cref="JObject"/>. An input
	/// that names no assignment groups (a deserialized input can lack them) still converts, with its scope as given, so that validation can report the missing groups together with the other problems.
	/// </remarks>
	public TicketDuplicateFindRequestV1 ToFindRequest()
		=> new(TicketType, AssignmentGroups, ComparisonRule)
		{
			TicketFilter = TicketFilter,
			Fields = Fields,
			ComparisonFields = ComparisonFields,
			ExactMatchFields = ExactMatchFields,
			DerivedFields = DerivedFields,
			Scope = AssignmentGroups is null ? Scope : TicketDedupScopes.Resolve(Scope, AssignmentGroups.Count),
			OrderBy = OrderBy,
			OrderDescending = OrderDescending,
			MaxTicketsPerGroup = MaxTicketsPerGroup,
			UseDisplayValues = UseDisplayValues,
		};
}
