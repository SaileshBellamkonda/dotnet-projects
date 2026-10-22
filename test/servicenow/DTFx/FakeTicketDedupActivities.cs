// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// A product adapter for the tests: it serves tickets from memory, records every query and update, and lets a test script a failure.
/// </summary>
internal sealed class FakeTicketDedupActivities : TicketDedupActivitiesBase
{
	/// <summary>
	/// Initializes a new instance of the <see cref="FakeTicketDedupActivities"/> class.
	/// </summary>
	/// <param name="ruleEngine">The engine that parses and applies the comparison rule, or <see langword="null"/> for the default engine.</param>
	public FakeTicketDedupActivities(IJsonLogicEngine? ruleEngine = null)
		: base(ruleEngine ?? JsonLogicEngine.Default)
	{
	}

	/// <summary>
	/// Gets the tickets of each assignment group, in the order the fake returns them.
	/// </summary>
	/// <value>The rows by group name.</value>
	public Dictionary<string, List<Dictionary<string, string?>>> Groups { get; } = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets the queries the activity issued, in order.
	/// </summary>
	/// <value>The queries.</value>
	public List<TicketQuery> Queries { get; } = [];

	/// <summary>
	/// Gets the updates the activity issued, in order.
	/// </summary>
	/// <value>The ticket type, the item and the expanded fields of each update.</value>
	public List<(string TicketType, TicketDuplicateResolveItemV1 Item, IReadOnlyDictionary<string, string> Fields)> Resolved { get; } = [];

	/// <summary>
	/// Gets or sets the failure that a query throws, if any.
	/// </summary>
	/// <value>The exception, or <see langword="null"/>.</value>
	public Exception? QueryFailure { get; set; }

	/// <summary>
	/// Gets or sets what an update does for an item; by default it succeeds.
	/// </summary>
	/// <value>A function that returns the status or throws.</value>
	public Func<TicketDuplicateResolveItemV1, TicketResolveStatus>? OnResolve { get; set; }

	/// <summary>
	/// Gets or sets a replacement for the decision whether a pair is a duplicate.
	/// </summary>
	/// <value>A function of the pair, or <see langword="null"/> to use the rule.</value>
	public Func<JsonObject, bool>? DuplicateOverride { get; set; }

	/// <inheritdoc/>
	protected override string IdField => "number";

	/// <inheritdoc/>
	protected override string RecordIdField => "sys_id";

	/// <inheritdoc/>
	protected override string DefaultOrderField => "sys_created_on";

	/// <summary>
	/// Adds tickets to a group.
	/// </summary>
	/// <param name="group">The group.</param>
	/// <param name="rows">The rows, oldest first.</param>
	public void Add(string group, params IReadOnlyList<Dictionary<string, string?>> rows)
	{
		if (!Groups.TryGetValue(group, out List<Dictionary<string, string?>>? list))
		{
			list = [];
			Groups[group] = list;
		}

		list.AddRange(rows);
	}

	/// <inheritdoc/>
	protected override Task<IReadOnlyList<IReadOnlyDictionary<string, string?>>> QueryTicketsAsync(TicketQuery query, CancellationToken cancellationToken)
	{
		Queries.Add(query);
		if (QueryFailure is not null)
		{
			throw QueryFailure;
		}

		IReadOnlyList<IReadOnlyDictionary<string, string?>> rows = Groups.TryGetValue(query.AssignmentGroup, out List<Dictionary<string, string?>>? list)
			? [.. list.Take(query.Limit)]
			: [];
		return Task.FromResult(rows);
	}

	/// <inheritdoc/>
	protected override Task<TicketResolveStatus> ResolveTicketAsync(string ticketType, TicketDuplicateResolveItemV1 item, IReadOnlyDictionary<string, string> fields, CancellationToken cancellationToken)
	{
		Resolved.Add((ticketType, item, fields));
		return Task.FromResult(OnResolve?.Invoke(item) ?? TicketResolveStatus.Resolved);
	}

	/// <inheritdoc/>
	protected override bool IsDuplicate(JsonLogicRule rule, JsonObject data)
		=> DuplicateOverride is { } custom ? custom(data) : base.IsDuplicate(rule, data);
}
