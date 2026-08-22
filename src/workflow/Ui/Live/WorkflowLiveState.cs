// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// What the live service is doing at the moment, as a toolbar shows it.
/// </summary>
public sealed record WorkflowLiveState
{
	/// <summary>Gets how the screen is being kept up to date.</summary>
	public required WorkflowLiveMode Mode { get; init; }

	/// <summary>Gets what the user chose, which is <see cref="WorkflowLiveChoice.Live"/> until they choose otherwise.</summary>
	public required WorkflowLiveChoice Choice { get; init; }

	/// <summary>Gets whether the API offers the events stream to this user, so that <see cref="WorkflowLiveChoice.Live"/> can be chosen.</summary>
	/// <value><see langword="false"/> until the discovery document has been read.</value>
	public required bool PushAvailable { get; init; }

	/// <summary>Gets the interval the screen is read at, or <see langword="null"/> when it is not read on a timer.</summary>
	/// <value>
	/// The chosen interval, or the default one while <see cref="Mode"/> is <see cref="WorkflowLiveMode.Polling"/> or
	/// <see cref="WorkflowLiveMode.Reconnecting"/> and the user chose <see cref="WorkflowLiveChoice.Live"/>.
	/// </value>
	public TimeSpan? PollingInterval { get; init; }

	/// <summary>Gets the interval used where the stream is not available or is down: 2 seconds on the server and 5 seconds in the browser.</summary>
	public required TimeSpan DefaultInterval { get; init; }
}
