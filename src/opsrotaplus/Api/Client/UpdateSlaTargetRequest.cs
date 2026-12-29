// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// Changes of an SLA target. A member that is <see langword="null"/> keeps its value.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateSlaTargetRequest
{
	/// <summary>Gets the minutes to resolve, at least 1.</summary>
	/// <value>The minutes to resolve, at least 1.</value>
	public int? ResolveMinutes { get; init; }

	/// <summary>Gets the percentage of the time after which a reminder goes out, 1 to 99.</summary>
	/// <value>The percentage of the time after which a reminder goes out, 1 to 99.</value>
	public int? WarnPercent { get; init; }

	/// <summary>Gets whether the warning point is removed.</summary>
	/// <value>Whether the warning point is removed.</value>
	public bool ClearWarnPercent { get; init; }

	/// <summary>Gets whether it is in use.</summary>
	/// <value>Whether it is in use.</value>
	public bool? IsActive { get; init; }
}
