// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Specifies the outcome of evaluating a condition.
/// </summary>
internal enum EscalationConditionResult
{
	/// <summary>The condition matches the data.</summary>
	Matched,

	/// <summary>The condition does not match the data.</summary>
	NotMatched,

	/// <summary>The condition cannot be evaluated; the caller decides what that means.</summary>
	Invalid,
}
