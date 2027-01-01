// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Dashboards;

/// <summary>One filter of a widget. Its operator is text, so that an operator of a later version survives load and save.</summary>
public sealed record DashboardFilter
{
	/// <summary>Gets the name of the field.</summary>
	/// <value>A field of the dataset.</value>
	public required string Field { get; init; }

	/// <summary>Gets the comparison.</summary>
	/// <value>Such as <c>equals</c>, <c>in</c> or <c>startsWith</c>.</value>
	public required string Operator { get; init; }

	/// <summary>Gets or sets the values to compare with.</summary>
	/// <value>Empty by default.</value>
	public IReadOnlyList<string> Values { get; set; } = [];

	/// <summary>Gets or sets the properties this version does not know.</summary>
	/// <value>Kept as read and written again; <see langword="null"/> when there are none.</value>
	[JsonExtensionData]
	[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "The serializer assigns extension data.")]
	public IDictionary<string, JsonElement>? AdditionalProperties { get; set; }
}
