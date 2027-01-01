// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Dashboards;

/// <summary>The stored form of a dashboard. It holds no markup, styles or addresses, and it is untrusted input when read.</summary>
/// <remarks>Properties with a default have a setter: the generated serializer would overwrite the default of an init-only property that a definition leaves out.</remarks>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public sealed record DashboardDefinition
{
	/// <summary>The format version this version writes.</summary>
	public const int CURRENT_SCHEMA_VERSION = 1;

	/// <summary>Gets the version of the format.</summary>
	/// <value><see cref="CURRENT_SCHEMA_VERSION"/> for a definition this version writes.</value>
	public required int SchemaVersion { get; init; }

	/// <summary>Gets the title, shown as text.</summary>
	/// <value>Any text.</value>
	public required string Title { get; init; }

	/// <summary>Gets or sets the description, shown as text.</summary>
	/// <value>Empty by default.</value>
	public string Description { get; set; } = string.Empty;

	/// <summary>Gets or sets the time range of the widgets.</summary>
	/// <value>The last 24 hours by default.</value>
	public DashboardTimeRange TimeRange { get; set; } = new() { Last = "PT24H" };

	/// <summary>Gets the refresh interval.</summary>
	/// <value>Seconds; 0 for no automatic refresh.</value>
	public int RefreshSeconds { get; init; }

	/// <summary>Gets or sets the widgets, in display, reading and focus order.</summary>
	/// <value>Empty by default.</value>
	public IReadOnlyList<DashboardWidget> Widgets { get; set; } = [];

	/// <summary>Gets or sets the properties this version does not know.</summary>
	/// <value>Kept as read and written again; <see langword="null"/> when there are none.</value>
	[JsonExtensionData]
	[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "The serializer assigns extension data.")]
	public IDictionary<string, JsonElement>? AdditionalProperties { get; set; }
}
