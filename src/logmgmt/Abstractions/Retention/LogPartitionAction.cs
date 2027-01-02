// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Retention;

/// <summary>A step that retention takes with a monthly partition.</summary>
public enum LogPartitionAction
{
	/// <summary>The detach is about to start.</summary>
	DetachStarted,

	/// <summary>The detach did not happen; the partition stayed attached.</summary>
	DetachAbandoned,

	/// <summary>The table and its entries were dropped.</summary>
	Dropped,

	/// <summary>The table was kept or attached again because of a hold or a longer retention.</summary>
	Reattached,
}
