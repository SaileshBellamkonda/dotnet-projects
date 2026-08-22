// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// Why a subscriber is asked to read again.
/// </summary>
public enum WorkflowLiveRefreshReason
{
	/// <summary>
	/// What the screen holds may be out of date by more than a change: the stream was opened or opened again, the tab
	/// came back, or updates were switched on. The screen reads the state in full, and only what its history lacks.
	/// </summary>
	Resync,

	/// <summary>The API announced that the instance changed.</summary>
	Change,

	/// <summary>A timer ran out: the screen looks whether anything moved on.</summary>
	Poll,
}
