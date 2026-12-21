// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// The store's notifications after commit: the routines of the workflow scripts are called so that they send nothing and
/// return the change payloads, and the store sends those, and the work-available signals it computes itself, once the call
/// has returned.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Why not inside the transaction.</strong> PostgreSQL serializes the commits of transactions that notify, and both
/// kinds of notification take the same lock, so every dispatch write queued behind the previous one's commit. A
/// <see cref="SignalSender"/> sends all that waits in one statement of its own, with one send in flight.
/// </para>
/// <para>
/// <strong>What can be lost.</strong> A signal queued and not yet sent when the process ends is lost, and so is the batch of a
/// send that fails. A worker polls, so a lost work-available signal costs latency only. A lost change signal is made up for:
/// the sender follows a failed or overflowing send with a payload that the change feed cannot read, which it answers with
/// <see cref="WorkflowChangeKind.ResyncRequired"/>.
/// </para>
/// <para>
/// <see cref="PostgreSqlWorkflowStoreOptions.EnableListenNotify"/> keeps its meaning: it governs listening only, and the
/// signals are sent either way.
/// </para>
/// </remarks>
internal sealed partial class PostgreSqlWorkflowStore
{
	private readonly Lock _signalLock = new();

	private SignalSender? _signalSender;

	private string? _workflowChannel;

	private string? _entityChannel;

	private string? _changeChannel;

	/// <summary>Gets the transport that sends the store's notifications, or <see langword="null"/>, the default, for one that sends through the store's own data source.</summary>
	/// <value>A transport of the tests; the registration never sets it.</value>
	internal ISignalTransport? SignalTransport { get; init; }

	/// <summary>Sends the notifications that wait, within the time the sender allows.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when what was queued before the call is sent, or when the time is up: a timeout is reported as a failed send, not thrown.</returns>
	internal Task FlushSignalsAsync(CancellationToken cancellationToken = default)
	{
		SignalSender? sender;
		lock (_signalLock)
		{
			sender = _signalSender;
		}

		return sender is null ? Task.CompletedTask : sender.FlushAsync(cancellationToken);
	}

	/// <summary>Sends what waits, with no further time than the sender allows, and ends the sender: later signals are dropped.</summary>
	/// <returns>A task that completes once the sender has ended.</returns>
	private ValueTask DisposeSignalsAsync()
	{
		SignalSender? sender;
		lock (_signalLock)
		{
			sender = _signalSender;
		}

		return sender is null ? ValueTask.CompletedTask : sender.DisposeAsync();
	}

	/// <summary>Queues the notifications of a write that has committed: the work-available signal of each target, then the change payloads.</summary>
	/// <param name="workTargets">The instances the write made work for, whose id is the payload of a work-available signal on the channel of their pool.</param>
	/// <param name="changePayloads">The change payloads the routine returned.</param>
	/// <remarks>Called only after the call has returned, so that nothing is queued for a write that failed or rolled back.</remarks>
	private void EnqueueSignals(ReadOnlySpan<string> workTargets, string[] changePayloads)
	{
		if (workTargets.IsEmpty && changePayloads.Length == 0)
		{
			return;
		}

		List<(string Channel, string Payload)> signals = new(workTargets.Length + changePayloads.Length);
		foreach (string target in workTargets)
		{
			signals.Add((EntityInstanceId.IsEntity(target) ? EntityChannel : WorkflowChannel, target));
		}

		foreach (string payload in changePayloads)
		{
			signals.Add((ChangeChannel, payload));
		}

		GetSignalSender().Enqueue(CollectionsMarshal.AsSpan(signals));
	}

	private string WorkflowChannel => _workflowChannel ??= ComputeChannelName(isEntity: false);

	private string EntityChannel => _entityChannel ??= ComputeChannelName(isEntity: true);

	private string ChangeChannel => _changeChannel ??= ChangeNotifications.ComputeChannelName(HubName);

	/// <summary>Gets the sender, creating it with the first signal.</summary>
	/// <returns>The sender.</returns>
	private SignalSender GetSignalSender()
	{
		lock (_signalLock)
		{
			return _signalSender ??= new SignalSender(SignalTransport ?? new PostgreSqlSignalTransport(DataSource), ChangeChannel, OnSignalSendFailed);
		}
	}

	/// <summary>Says that a send failed, or that the end of the store waited too long for one. Never throws, as the sender requires.</summary>
	/// <param name="exception">What stopped the send.</param>
	private void OnSignalSendFailed(Exception exception)
	{
		Logger.LogWorkflowStoreSignalSendFailed(exception);
		Metrics.RecordSignalSendFailure();
	}

	/// <summary>Reads the change payloads a routine returned in its first result column.</summary>
	/// <param name="record">The row of the call.</param>
	/// <returns>The payloads; none when the column is <c>NULL</c>.</returns>
	private static Task<string[]> ReadChangePayloadsAsync(IPostgreSqlRecord record)
		=> Task.FromResult(record.IsDBNull(0) ? [] : record.GetFieldValue<string[]>(0));
}
