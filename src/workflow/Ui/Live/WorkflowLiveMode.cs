// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// How a screen is being kept up to date at the moment, which the toolbar of a screen shows.
/// </summary>
/// <remarks>
/// <see cref="WorkflowLiveState.Mode"/> reports it. A mode describes the tab as a whole, and a tab follows at most one
/// instance at a time.
/// </remarks>
public enum WorkflowLiveMode
{
	/// <summary>Nothing is followed, so nothing is read by itself.</summary>
	Idle,

	/// <summary>The user chose <see cref="WorkflowLiveChoice.Off"/>: the screen reads only when asked to.</summary>
	Off,

	/// <summary>The browser tab is hidden: no stream is open and no timer runs. It resumes, and reads once, when the tab is shown.</summary>
	Paused,

	/// <summary>The events stream is being opened for the first time.</summary>
	Connecting,

	/// <summary>The events stream is open: a change is shown as soon as the API announces it.</summary>
	Live,

	/// <summary>The screen reads on a timer, whether the user chose that or the stream is not offered.</summary>
	Polling,

	/// <summary>The stream is down: the screen reads on a timer meanwhile, and the stream is opened again after a pause.</summary>
	Reconnecting,

	/// <summary>The user has to sign in again: nothing is read by itself any more.</summary>
	SignInRequired,
}
