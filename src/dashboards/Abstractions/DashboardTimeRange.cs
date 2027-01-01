// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Dashboards;

/// <summary>A time range relative to now.</summary>
public sealed record DashboardTimeRange
{
	/// <summary>Gets how far back the range reaches.</summary>
	/// <value>An ISO 8601 duration, such as <c>PT24H</c>.</value>
	public required string Last { get; init; }

	/// <summary>Gets or sets the properties this version does not know.</summary>
	/// <value>Kept as read and written again; <see langword="null"/> when there are none.</value>
	[JsonExtensionData]
	[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "The serializer assigns extension data.")]
	public IDictionary<string, JsonElement>? AdditionalProperties { get; set; }
}
