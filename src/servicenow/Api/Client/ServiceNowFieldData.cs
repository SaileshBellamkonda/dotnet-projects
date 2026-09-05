// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Represents a ServiceNow field value containing raw value, display value, and optional reference link.
/// </summary>
/// <remarks>
/// Returned for each field when <see cref="ServiceNowEnums.DisplayValuePreference"/> is set to
/// <see cref="ServiceNowEnums.DisplayValuePreference.All"/>.
/// </remarks>
public sealed class ServiceNowFieldData
{
	/// <summary>Gets or sets the raw value of the ServiceNow field.</summary>
	/// <value>The sys_id or primitive value for the field as returned by the ServiceNow API.</value>
	[JsonPropertyName("value")]
	public required string Value { get; set; }

	/// <summary>Gets or sets the human-readable display value of the ServiceNow field.</summary>
	/// <value>The display label shown in the ServiceNow UI, or <see langword="null"/> if not requested.</value>
	[JsonPropertyName("display_value")]
	public string? DisplayValue { get; set; }

	/// <summary>Gets or sets the reference link URL for navigating to the referenced record.</summary>
	/// <value>The absolute REST API URL to the referenced record, or <see langword="null"/> if not a reference field or links are excluded.</value>
	[JsonPropertyName("link")]
	public string? Link { get; set; }
}
