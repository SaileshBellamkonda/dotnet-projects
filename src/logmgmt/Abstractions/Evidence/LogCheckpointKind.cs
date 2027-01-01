// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Evidence;

/// <summary>What a checkpoint records.</summary>
public enum LogCheckpointKind
{
	/// <summary>The entries that arrived in one time window.</summary>
	Window,

	/// <summary>What was covered of a month when retention dropped it.</summary>
	Retirement,
}
