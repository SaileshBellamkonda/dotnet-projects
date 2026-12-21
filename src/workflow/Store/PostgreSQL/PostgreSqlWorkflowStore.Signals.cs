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

	private bool _signalsDisposed;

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
			_signalsDisposed = true;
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

		GetSignalSender()?.Enqueue(CollectionsMarshal.AsSpan(signals));
	}

	/// <summary>Runs the call of a write, and when it ends without an answer from the server, queues what the write may have committed.</summary>
	/// <typeparam name="T">What the call returns.</typeparam>
	/// <param name="workTargets">The instances the write makes work for, as <see cref="EnqueueSignals"/> takes them.</param>
	/// <param name="call">The call of the routine, which dispatches it and returns what it answered.</param>
	/// <returns>A task that returns what the call returned.</returns>
	/// <remarks>
	/// Signals are queued after the call returns, so a write that commits and then loses its reply (a dropped connection, a
	/// timeout, a cancellation) would send none, where the transaction used to send them itself. Any failure except an error
	/// the server answered with, which rolled the write back, leaves the outcome unknown. Then the work-available signal of each
	/// target is queued, which costs a spurious wake-up at most, and the change feed is told that signals may be missing, so
	/// that watchers read again. The exception goes on as it was.
	/// </remarks>
	private async Task<T> ExecuteSignalingAsync<T>(string[] workTargets, Func<Task<T>> call)
	{
		try
		{
			return await call().ConfigureAwait(false);
		}
		catch (Exception ex) when (IsOutcomeUnknown(ex))
		{
			EnqueueUnknownOutcome(workTargets);
			throw;
		}
	}

	/// <summary>Tells whether a failed call may have committed.</summary>
	/// <param name="exception">What the call threw.</param>
	/// <returns><see langword="false"/> for an error the server answered with, which rolled the write back; <see langword="true"/> otherwise.</returns>
	/// <remarks>
	/// A fatal error, and one of the classes of a connection that ended (08) or of an operator that stopped the server (57),
	/// is the server giving up a session, not refusing a write, and is treated as unknown as well.
	/// </remarks>
	private static bool IsOutcomeUnknown(Exception exception)
		=> exception is not PostgresException postgres
			|| postgres.Severity is "FATAL" or "PANIC"
			|| postgres.SqlState.StartsWith("08", StringComparison.Ordinal)
			|| postgres.SqlState.StartsWith("57", StringComparison.Ordinal);

	private void EnqueueUnknownOutcome(string[] workTargets)
	{
		EnqueueSignals(workTargets, []);
		GetSignalSender()?.MarkLost();
	}

	private string WorkflowChannel => _workflowChannel ??= ComputeChannelName(isEntity: false);

	private string EntityChannel => _entityChannel ??= ComputeChannelName(isEntity: true);

	private string ChangeChannel => _changeChannel ??= ChangeNotifications.ComputeChannelName(HubName);

	/// <summary>Gets the sender, creating it with the first signal.</summary>
	/// <returns>The sender, or <see langword="null"/> once the store was disposed: a write that ends after that queues nothing, because nobody would dispose a new sender.</returns>
	private SignalSender? GetSignalSender()
	{
		lock (_signalLock)
		{
			if (_signalsDisposed)
			{
				return null;
			}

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
