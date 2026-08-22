// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// What a subscriber answers once it has read again: whether it still wants to be told.
/// </summary>
public enum WorkflowLiveFollow
{
	/// <summary>The subscriber still wants to be told what changes.</summary>
	Continue,

	/// <summary>
	/// Nothing more will change for the subscriber, as with an instance that has finished. Its subscription ends, and the
	/// stream and the timer stop once no subscription is left.
	/// </summary>
	Finished,
}
