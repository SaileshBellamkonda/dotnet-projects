// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Where an approval a store keeps stands.
/// </summary>
/// <remarks>
/// Serialized by name. Only <see cref="Pending"/> accepts a decision, and no approval ever returns to it.
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WorkflowApprovalStatus
{
	/// <summary>Waiting for a decision.</summary>
	Pending,

	/// <summary>Granted.</summary>
	Approved,

	/// <summary>Refused.</summary>
	Denied,

	/// <summary>Expired with nobody deciding.</summary>
	TimedOut,

	/// <summary>Closed without a decision: the workflow withdrew it, or the execution that asked ended or was replaced.</summary>
	Closed,
}
