// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// This provider's <see cref="IWorkflowChangeFeed"/> surface: the store sends a notification on a channel of its own
/// (<c>WORKFLOW.FN_CHANGE_CHANNEL</c>) for each change it writes to an instance, and one dedicated connection per store
/// listens on it for every watcher.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Independent of the work-available signal.</strong> Not governed by
/// <see cref="PostgreSqlWorkflowStoreOptions.EnableListenNotify"/>, which belongs to workers that wait for work: a host that
/// serves watchers and no workers needs this and not that, and nothing here is started until the first watch. A worker
/// listens on the channels of <c>WORKFLOW.FN_NOTIFY_CHANNEL</c> and is never woken by a change.
/// </para>
/// <para>
/// <strong>What is signalled, and when.</strong> The store sends each signal after the commit of the change, so that a
/// woken watcher can never read what is not committed. The routines build the payload (<c>WORKFLOW.FN_CHANGE_PAYLOAD</c>)
/// and return it to the store, which passes them a parameter that makes them send nothing (see
/// <c>PostgreSqlWorkflowStore.Signals.cs</c>). A signal is lost when the process ends between the commit and the send, when
/// a send fails or when too many wait; the watchers are then told to read again, and a watcher that must not miss a change
/// also reads on a timer. The routines and the changes they signal: <c>SP_CREATE_WORKFLOW</c> (<c>Created</c>, a replacement included), <c>SP_CHECKPOINT_WORKFLOW</c>
/// (<c>Checkpointed</c>, and <c>Created</c> for each instance the turn starts), <c>SP_SEND_MESSAGES</c> (<c>Created</c> for
/// each instance it starts), <c>FN_CLAIM_STEP</c> (<c>StepClaimed</c>), <c>SP_COMPLETE_STEP</c> (<c>StepCompleted</c>),
/// <c>SP_ABANDON_STEP</c> (<c>StepAbandoned</c>) and <c>SP_RESOLVE_APPROVAL</c> (<c>ApprovalResolved</c>, when the decision
/// is accepted). The payload is a small JSON object with the instance, the execution and the kind.
/// </para>
/// <para>
/// A store of this version requires the workflow schema at version 2 and refuses to start on an older one, with a generic
/// host. A store of an older version, running against the upgraded schema, calls the routines without the new parameter, so
/// its commits still queue the signals inside the transaction.
/// </para>
/// </remarks>
internal sealed partial class PostgreSqlWorkflowStore : IWorkflowChangeFeed
{
	private readonly Lock _changeFeedLock = new();
	private ChangeFeedBroker? _changeFeed;

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="filter"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The instance id of <paramref name="filter"/> is empty, or white space.</exception>
	/// <exception cref="ObjectDisposedException">The store was disposed.</exception>
	IAsyncEnumerable<WorkflowChange> IWorkflowChangeFeed.WatchAsync(WorkflowChangeFilter filter, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(filter);
		if (filter.InstanceId is not null)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(filter.InstanceId, nameof(filter));
		}

		ObjectDisposedException.ThrowIf(_disposed, this);

		return WatchAfterTheSendAsync(filter, cancellationToken);
	}

	/// <summary>Sends the notifications that wait, and then watches.</summary>
	/// <param name="filter">Which changes to be told about.</param>
	/// <param name="cancellationToken">A token to observe while the watch runs.</param>
	/// <returns>The watch of the broker.</returns>
	/// <remarks>
	/// What this store's earlier writes signalled is committed by then, so a watch that begins after those writes returned
	/// does not hear of the signal of an earlier write as its first item after the resync. The broker's listener starts
	/// listening only after this, when no other watch is running.
	/// </remarks>
	private async IAsyncEnumerable<WorkflowChange> WatchAfterTheSendAsync(WorkflowChangeFilter filter, [EnumeratorCancellation] CancellationToken cancellationToken)
	{
		await FlushSignalsAsync(cancellationToken).ConfigureAwait(false);
		await foreach (WorkflowChange change in GetChangeFeed().Watch(filter, cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
		{
			yield return change;
		}
	}

	/// <summary>Gets the broker the watchers share, creating it, and with it the listener, on first use.</summary>
	/// <returns>The broker.</returns>
	/// <remarks>Nothing connects until a watch is enumerated: the listener is started by the broker, with the first watcher.</remarks>
	private ChangeFeedBroker GetChangeFeed()
	{
		lock (_changeFeedLock)
		{
			return _changeFeed ??= new ChangeFeedBroker(new PostgreSqlChangeListener(GetListenerDataSource(), HubName, Logger, Metrics, TimeProvider));
		}
	}

	/// <summary>Ends every watch and closes the connection they share. A later watch opens one again.</summary>
	/// <returns>A task that completes once the connection is closed.</returns>
	private async Task StopChangeFeedAsync()
	{
		ChangeFeedBroker? changeFeed;
		lock (_changeFeedLock)
		{
			changeFeed = _changeFeed;
		}

		if (changeFeed is not null)
		{
			await changeFeed.StopAsync().ConfigureAwait(false);
		}
	}

	/// <summary>Ends every watch for good and closes the connection they share.</summary>
	/// <returns>A task that completes once the connection is closed.</returns>
	private async Task DisposeChangeFeedAsync()
	{
		ChangeFeedBroker? changeFeed;
		lock (_changeFeedLock)
		{
			changeFeed = _changeFeed;
			_changeFeed = null;
		}

		if (changeFeed is not null)
		{
			await changeFeed.DisposeAsync().ConfigureAwait(false);
		}
	}
}
