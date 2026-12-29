// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// The assignment group an alert moves to.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReassignAlertRequest
{
	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public required Guid AssignmentGroupId { get; init; }
}
