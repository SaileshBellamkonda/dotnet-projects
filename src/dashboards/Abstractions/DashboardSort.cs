// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Dashboards;

/// <summary>The sort order of a widget.</summary>
public sealed record DashboardSort
{
	/// <summary>Gets the name of the field to sort by.</summary>
	/// <value>A field of the dataset.</value>
	public required string Field { get; init; }

	/// <summary>Gets whether the largest value comes first.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Descending { get; init; }

	/// <summary>Gets or sets the properties this version does not know.</summary>
	/// <value>Kept as read and written again; <see langword="null"/> when there are none.</value>
	[JsonExtensionData]
	[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "The serializer assigns extension data.")]
	public IDictionary<string, JsonElement>? AdditionalProperties { get; set; }
}
