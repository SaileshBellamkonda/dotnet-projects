// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// What a subscriber needs besides being told about changes.
/// </summary>
public sealed record WorkflowLiveSubscriptionOptions
{
	/// <summary>
	/// Gets whether the subscriber is also told on a timer while the events stream is open, because what it reads is not
	/// announced by the stream. The log lines of an execution are such a thing: the API signals no log line, so a view that
	/// follows a log is asked again every few seconds even when the stream is open.
	/// </summary>
	/// <value><see langword="false"/> by default: the stream's own announcements are enough.</value>
	public bool TimedWhileLive { get; init; }

	/// <summary>
	/// Gets whether the subscriber waits for a result the user asked for, such as the reply of an entity call, so that the
	/// choice <see cref="WorkflowLiveChoice.Off"/> does not apply to it: it is read on a timer at the default interval
	/// instead. A hidden tab and a sign-in that has ended still stop it.
	/// </summary>
	/// <value><see langword="false"/> by default: the user's choice decides.</value>
	public bool PollsWhenOff { get; init; }
}
