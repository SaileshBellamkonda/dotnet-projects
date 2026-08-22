// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// Keeps the workflow screens of one browser tab up to date: it owns the events stream, the timer that stands in for it,
/// the user's choice between them, and the pause while the tab is hidden, and it tells the screens when to read again.
/// </summary>
/// <remarks>
/// <para>
/// <strong>One per tab.</strong> The service is registered with a scoped lifetime, which is one Blazor Server circuit or
/// one browser application, so a tab holds at most one events stream whatever its screens do. A browser allows six
/// connections to a host over HTTP/1.1, and a stream that every component opened for itself would use them up.
/// Subscribing to the instance that is already followed shares its stream, and subscribing to another instance ends the
/// subscriptions of the one before.
/// </para>
/// <para>
/// <strong>Modes.</strong> With the choice <see cref="WorkflowLiveChoice.Live"/> and a deployment that reports the
/// <c>workflow.events</c> feature, the screens are told when the API announces a change. Otherwise, while the stream is
/// down, and when the user chose an interval, they are told at an interval. A hidden tab closes the stream and stops the
/// timer, and reading resumes, with one <see cref="WorkflowLiveRefreshReason.Resync"/>, when the tab is shown.
/// </para>
/// <para>
/// <strong>Nothing starts before a screen is interactive.</strong> A page that is only rendered ahead on the server has
/// no browser to ask for storage or visibility and must not open a stream, so a screen subscribes after its first render.
/// The service is a replaceable part: a host or a test registers its own implementation in its place.
/// </para>
/// </remarks>
public interface IWorkflowLiveService
{
	/// <summary>Raised when <see cref="State"/> changes. It can be raised on any thread.</summary>
	event EventHandler? StateChanged;

	/// <summary>Gets what the service is doing, as a toolbar shows it.</summary>
	WorkflowLiveState State { get; }

	/// <summary>
	/// Reads what the browser remembers of the user's choice and whether the API offers the events stream, so that a
	/// toolbar can show the choice before anything is followed.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// It is safe to call more than once, and it is part of every subscription. A browser that cannot be asked, or whose
	/// storage is blocked, leaves the default choice in place.
	/// </para>
	/// </remarks>
	Task InitializeAsync(CancellationToken cancellationToken = default);

	/// <summary>Changes how the screens are kept up to date, and remembers it in the browser.</summary>
	/// <param name="choice">The choice.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// The change applies at once; a storage that is blocked only means it is not remembered. Leaving
	/// <see cref="WorkflowLiveChoice.Off"/> reads once more, with <see cref="WorkflowLiveRefreshReason.Resync"/>.
	/// </para>
	/// </remarks>
	Task SetChoiceAsync(WorkflowLiveChoice choice, CancellationToken cancellationToken = default);

	/// <summary>Asks to be told when an instance changes.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to follow.</param>
	/// <param name="handler">Reads the screen again, and says whether it still wants to be told.</param>
	/// <param name="options">What the subscriber needs besides changes, or <see langword="null"/> for none.</param>
	/// <returns>The subscription, which ends when it is disposed or when the handler answers <see cref="WorkflowLiveFollow.Finished"/>.</returns>
	/// <remarks>
	/// <para>
	/// Nothing is read by the call itself: the screen has just read what it shows. The stream, when there is one, starts
	/// with a <see cref="WorkflowLiveRefreshReason.Resync"/>, which leaves no gap between that read and the first change.
	/// The tab follows one instance at a time: the subscriptions to another instance end, and their handlers are not
	/// called again.
	/// </para>
	/// </remarks>
	IDisposable Subscribe(string taskHub, string instanceId, WorkflowLiveRefreshHandler handler, WorkflowLiveSubscriptionOptions? options = null);
}
