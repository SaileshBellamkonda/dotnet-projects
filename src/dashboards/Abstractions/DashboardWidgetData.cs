// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Dashboards;

/// <summary>The query of a widget.</summary>
public sealed record DashboardWidgetData
{
	/// <summary>Gets the identifier of the data source.</summary>
	/// <value>Such as <c>workflow</c>.</value>
	public required string Source { get; init; }

	/// <summary>Gets the identifier of the dataset.</summary>
	/// <value>A dataset of the source.</value>
	public required string Dataset { get; init; }

	/// <summary>Gets the scope to read.</summary>
	/// <value><see langword="null"/> when the viewer picks; written also then.</value>
	public string? Scope { get; init; }

	/// <summary>Gets or sets the filters, combined with AND.</summary>
	/// <value>Empty by default.</value>
	public IReadOnlyList<DashboardFilter> Filters { get; set; } = [];

	/// <summary>Gets the fields to group by.</summary>
	/// <value><see langword="null"/> for the default of the dataset.</value>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyList<string>? GroupBy { get; init; }

	/// <summary>Gets the measures to show.</summary>
	/// <value><see langword="null"/> for the default of the dataset.</value>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyList<string>? Measures { get; init; }

	/// <summary>Gets the sort order.</summary>
	/// <value><see langword="null"/> for the order of the dataset.</value>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public DashboardSort? Sort { get; init; }

	/// <summary>Gets the largest number of rows.</summary>
	/// <value><see langword="null"/> for the limit of the dataset.</value>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public int? Limit { get; init; }

	/// <summary>Gets the width of the intervals of a series.</summary>
	/// <value>An ISO 8601 duration, or <see langword="null"/>.</value>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Bucket { get; init; }

	/// <summary>Gets or sets the properties this version does not know.</summary>
	/// <value>Kept as read and written again; <see langword="null"/> when there are none.</value>
	[JsonExtensionData]
	[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "The serializer assigns extension data.")]
	public IDictionary<string, JsonElement>? AdditionalProperties { get; set; }
}
