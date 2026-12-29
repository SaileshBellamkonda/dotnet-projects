// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>Says whether an alert signal reports a problem or the end of one.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AlertSignalStatusV1>))]
public enum AlertSignalStatusV1
{
	/// <summary>The problem is present.</summary>
	[JsonStringEnumMemberName("firing")]
	Firing = 0,

	/// <summary>The sender says that the problem ended.</summary>
	[JsonStringEnumMemberName("resolved")]
	Resolved = 1
}
