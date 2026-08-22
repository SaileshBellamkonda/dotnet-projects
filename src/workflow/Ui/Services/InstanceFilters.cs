// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>The serialization of the remembered order of the list of instances, which needs no reflection.</summary>
[JsonSerializable(typeof(string))]
internal sealed partial class InstanceOrderJsonContext : JsonSerializerContext;

/// <summary>What the list of instances shows, as the query of its address says it.</summary>
/// <param name="NamePrefix">The start of the workflow name, or <see langword="null"/> for any.</param>
/// <param name="InstanceIdPrefix">The start of the instance id, or <see langword="null"/> for any.</param>
/// <param name="Status">The published name of a status, or <see langword="null"/> for any.</param>
/// <param name="Tag">A tag as <c>key:value</c>, or <see langword="null"/> for any.</param>
/// <param name="CreatedFrom">The earliest creation time, or <see langword="null"/> for no bound.</param>
/// <param name="CreatedTo">The time that creation times must be before, itself excluded, or <see langword="null"/> for no bound.</param>
/// <param name="CompletedFrom">The earliest completion time, or <see langword="null"/> for no bound.</param>
/// <param name="CompletedTo">The time that completion times must be before, itself excluded, or <see langword="null"/> for no bound.</param>
/// <param name="Sort">
/// <see cref="NEWEST_FIRST"/> or <see cref="OLDEST_FIRST"/>, or <see langword="null"/> when no order is named, which
/// leaves it to the order the user chose last.
/// </param>
/// <param name="ShowHidden">Whether hidden instances are listed besides the others.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed record InstanceFilters(
	string? NamePrefix,
	string? InstanceIdPrefix,
	string? Status,
	string? Tag,
	DateTimeOffset? CreatedFrom,
	DateTimeOffset? CreatedTo,
	DateTimeOffset? CompletedFrom = null,
	DateTimeOffset? CompletedTo = null,
	string? Sort = null,
	bool ShowHidden = false)
{
	/// <summary>The name of the workflow name in the query.</summary>
	public const string NAME_PARAMETER = "name";

	/// <summary>The name of the instance id in the query.</summary>
	public const string ID_PARAMETER = "id";

	/// <summary>The name of the status in the query.</summary>
	public const string STATUS_PARAMETER = "status";

	/// <summary>The name of the tag in the query.</summary>
	public const string TAG_PARAMETER = "tag";

	/// <summary>The name of the earliest creation time in the query.</summary>
	public const string CREATED_FROM_PARAMETER = "createdFrom";

	/// <summary>The name, in the query, of the time that creation times must be before.</summary>
	public const string CREATED_TO_PARAMETER = "createdTo";

	/// <summary>The name of the earliest completion time in the query.</summary>
	public const string COMPLETED_FROM_PARAMETER = "completedFrom";

	/// <summary>The name, in the query, of the time that completion times must be before.</summary>
	public const string COMPLETED_TO_PARAMETER = "completedTo";

	/// <summary>The name of the order in the query.</summary>
	public const string SORT_PARAMETER = "sort";

	/// <summary>The name of the choice to list hidden instances in the query.</summary>
	public const string SHOW_HIDDEN_PARAMETER = "showHidden";

	/// <summary>The order that lists the newest instances first, as the API names it.</summary>
	public const string NEWEST_FIRST = "createdDesc";

	/// <summary>The order that lists the oldest instances first, as the API names it.</summary>
	public const string OLDEST_FIRST = "createdAsc";

	// The only text of the choice to list hidden instances that the query holds.
	private const string TRUE_VALUE = "true";

	/// <summary>
	/// Gets the preference that remembers the order the user chose. A server rendering the next page sees it, so that the
	/// list comes in that order from the first render.
	/// </summary>
	public static UiPreferenceKey<string> OrderPreference { get; } = new("workflow", "instance-order", InstanceOrderJsonContext.Default.String, serverVisible: true);

	/// <summary>Gets the filters that leave nothing out.</summary>
	public static InstanceFilters None { get; } = new(null, null, null, null, null, null);

	/// <summary>Gets whether nothing is filtered, whatever the order.</summary>
	public bool IsDefault => this with { Sort = null } == None;

	/// <summary>Reads the filters of an address.</summary>
	/// <param name="address">An absolute address.</param>
	/// <returns>The filters; a value that cannot be read is left out.</returns>
	public static InstanceFilters From(string address) => new(
		WorkflowAddress.QueryValue(address, NAME_PARAMETER),
		WorkflowAddress.QueryValue(address, ID_PARAMETER),
		WorkflowStatusText.Parse(WorkflowAddress.QueryValue(address, STATUS_PARAMETER)),
		WorkflowAddress.QueryValue(address, TAG_PARAMETER),
		WorkflowLocalTime.FromQuery(WorkflowAddress.QueryValue(address, CREATED_FROM_PARAMETER)),
		WorkflowLocalTime.FromQuery(WorkflowAddress.QueryValue(address, CREATED_TO_PARAMETER)),
		WorkflowLocalTime.FromQuery(WorkflowAddress.QueryValue(address, COMPLETED_FROM_PARAMETER)),
		WorkflowLocalTime.FromQuery(WorkflowAddress.QueryValue(address, COMPLETED_TO_PARAMETER)),
		OrderOf(WorkflowAddress.QueryValue(address, SORT_PARAMETER)),
		string.Equals(WorkflowAddress.QueryValue(address, SHOW_HIDDEN_PARAMETER), TRUE_VALUE, StringComparison.OrdinalIgnoreCase));

	/// <summary>Reads the name of an order.</summary>
	/// <param name="value">The text, or <see langword="null"/>.</param>
	/// <returns><see cref="NEWEST_FIRST"/>, <see cref="OLDEST_FIRST"/>, or <see langword="null"/> for any other text.</returns>
	public static string? OrderOf(string? value)
	{
		if (string.Equals(value, NEWEST_FIRST, StringComparison.OrdinalIgnoreCase))
		{
			return NEWEST_FIRST;
		}

		return string.Equals(value, OLDEST_FIRST, StringComparison.OrdinalIgnoreCase) ? OLDEST_FIRST : null;
	}

	/// <summary>Reads the filters of a query string.</summary>
	/// <param name="query">The query without the leading question mark.</param>
	/// <returns>The filters; anything that is no filter, or cannot be read, is left out.</returns>
	public static InstanceFilters FromQueryString(string query)
	{
		ArgumentNullException.ThrowIfNull(query);

		return From("http://localhost/?" + query);
	}

	/// <summary>Writes the filters that are set as a query string, which <see cref="FromQueryString"/> reads back.</summary>
	/// <returns>The query without the leading question mark; empty when nothing is filtered.</returns>
	public string ToQueryString() => string.Join('&', ToQuery()
		.Where(static parameter => parameter.Value is string)
		.Select(static parameter => $"{parameter.Key}={Uri.EscapeDataString((string)parameter.Value!)}"));

	/// <summary>Writes the filters as the parameters of a query; a filter that is not set removes its parameter.</summary>
	/// <returns>The parameters.</returns>
	public Dictionary<string, object?> ToQuery() => new(StringComparer.Ordinal)
	{
		[NAME_PARAMETER] = NamePrefix,
		[ID_PARAMETER] = InstanceIdPrefix,
		[STATUS_PARAMETER] = Status,
		[TAG_PARAMETER] = Tag,
		[CREATED_FROM_PARAMETER] = WorkflowLocalTime.ToQuery(CreatedFrom),
		[CREATED_TO_PARAMETER] = WorkflowLocalTime.ToQuery(CreatedTo),
		[COMPLETED_FROM_PARAMETER] = WorkflowLocalTime.ToQuery(CompletedFrom),
		[COMPLETED_TO_PARAMETER] = WorkflowLocalTime.ToQuery(CompletedTo),
		[SORT_PARAMETER] = Sort,
		[SHOW_HIDDEN_PARAMETER] = ShowHidden ? TRUE_VALUE : null,
	};
}
