// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// An alert to open. A report with the key of an open alert updates that alert instead.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpenAlertRequest
{
	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the key that makes a repeated report the same alert, at most 512 characters.</summary>
	/// <value>
	/// The key that makes a repeated report the same alert, at most 512 characters. A key that starts with <c>intake:</c>,
	/// in any case, is reserved for the service and refused.
	/// </value>
	public required string DedupKey { get; init; }

	/// <summary>Gets the data of the alert, a JSON object.</summary>
	/// <value>The data of the alert, a JSON object.</value>
	public JsonNode? Data { get; init; }

	/// <summary>Gets the severity, <c>Low</c>, <c>Medium</c>, <c>High</c> or <c>Critical</c>, or <see langword="null"/> for the default.</summary>
	/// <value>The severity, <c>Low</c>, <c>Medium</c>, <c>High</c> or <c>Critical</c>, or <see langword="null"/> for the default.</value>
	public string? Severity { get; init; }
}
