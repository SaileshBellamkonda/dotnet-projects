// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// The source of raw change notifications behind the change feed: the seam a test replaces so that the feed's fan-out,
/// coalescing and resync can be proven without a database.
/// </summary>
internal interface IChangeListener
{
	/// <summary>Listens until canceled, reconnecting by itself when the connection is lost, and reports to <paramref name="onEvent"/>.</summary>
	/// <param name="onEvent">
	/// Called for every connection and every notification, on whatever thread observes it. It must return quickly and never
	/// throws, so that a slow consumer can never hold up the connection that feeds it.
	/// </param>
	/// <param name="cancellationToken">A token that ends the listening.</param>
	/// <returns>A task that completes once the listening has stopped.</returns>
	Task ListenAsync(Action<ChangeListenerEvent> onEvent, CancellationToken cancellationToken);
}
