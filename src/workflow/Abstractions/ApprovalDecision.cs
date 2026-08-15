// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// What became of an approval.
/// </summary>
/// <remarks>
/// Serialized by name. <see cref="TimeOut"/> is first so that a default value never reads as consent.
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ApprovalDecision
{
	/// <summary>Nobody decided before the approval expired.</summary>
	TimeOut,

	/// <summary>The approval was granted.</summary>
	Approve,

	/// <summary>The approval was refused. A reason always accompanies it.</summary>
	Deny,
}
