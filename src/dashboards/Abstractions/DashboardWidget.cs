// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Dashboards;

/// <summary>One widget. It is one flat shape for every kind, so that a kind this version does not know survives load and save.</summary>
public sealed record DashboardWidget
{
	/// <summary>Gets the identifier, unique in its dashboard.</summary>
	/// <value>A short text.</value>
	public required string Id { get; init; }

	/// <summary>Gets the kind of the widget.</summary>
	/// <value>One of <see cref="DashboardWidgetKinds"/>, or a kind of a later version.</value>
	public required string Kind { get; init; }

	/// <summary>Gets or sets the title, shown as text.</summary>
	/// <value>Empty by default.</value>
	public string Title { get; set; } = string.Empty;

	/// <summary>Gets or sets the number of grid columns the widget spans.</summary>
	/// <value>1 to 12.</value>
	public int Width { get; set; } = 12;

	/// <summary>Gets or sets the height preset.</summary>
	/// <value><c>small</c>, <c>medium</c> or <c>large</c>.</value>
	public string Height { get; set; } = "medium";

	/// <summary>Gets what the widget reads.</summary>
	/// <value><see langword="null"/> for a widget without data, such as a text.</value>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public DashboardWidgetData? Data { get; init; }

	/// <summary>Gets or sets the settings of the kind.</summary>
	/// <value>Empty by default.</value>
	public IReadOnlyDictionary<string, JsonElement> Options { get; set; } = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

	/// <summary>Gets or sets the properties this version does not know.</summary>
	/// <value>Kept as read and written again; <see langword="null"/> when there are none.</value>
	[JsonExtensionData]
	[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "The serializer assigns extension data.")]
	public IDictionary<string, JsonElement>? AdditionalProperties { get; set; }
}
