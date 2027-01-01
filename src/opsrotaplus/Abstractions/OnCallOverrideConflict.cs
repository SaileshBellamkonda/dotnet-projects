// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>Why a new override does not fit the ones that are in force.</summary>
public enum OnCallOverrideConflict
{
	/// <summary>An override of the group for the same replaced person, or for the whole group, overlaps in time.</summary>
	Overlap,

	/// <summary>One person would be replaced and replacing at the same time in the group.</summary>
	Chain,
}
