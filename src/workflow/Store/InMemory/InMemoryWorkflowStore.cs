// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// The workflow store that keeps a task hub in process memory.
/// </summary>
/// <remarks>
/// It behaves as the routines of the PostgreSQL store do. Every operation holds the lock of its
/// <see cref="InMemoryWorkflowDatabase"/> for its whole length and checks everything that can refuse it before it
/// writes, so an operation that fails changes nothing. A refusal reaches the caller through the returned task.
/// </remarks>
/// <param name="options">The options of the store.</param>
/// <param name="database">The data the store works on, or <see langword="null"/> for data of its own.</param>
/// <param name="timeProvider">The clock of the store, or <see langword="null"/> for the system clock.</param>
internal sealed partial class InMemoryWorkflowStore(
	InMemoryWorkflowStoreOptions options,
	InMemoryWorkflowDatabase? database = null,
	TimeProvider? timeProvider = null) : IWorkflowStore, IWorkAvailableSignal, IWorkflowNameFilteringStore
{
	private readonly InMemoryWorkflowDatabase _database = database ?? new();
	private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

	/// <inheritdoc />
	public string HubName => options.HubName;

	/// <inheritdoc />
	public Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default)
		=> ExecuteAsync(static (_, _) => true, cancellationToken);

	/// <inheritdoc />
	public async Task DeleteAsync(CancellationToken cancellationToken = default)
	{
		await Task.CompletedTask.ConfigureAwait(false);
		cancellationToken.ThrowIfCancellationRequested();

		lock (_database.Gate)
		{
			_database.RemoveHub(HubName);
		}
	}

	/// <inheritdoc />
	public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

	/// <inheritdoc />
	public Task StopAsync(bool isForced, CancellationToken cancellationToken = default)
	{
		lock (_database.Gate)
		{
			EndWatches();
		}

		return Task.CompletedTask;
	}

	/// <summary>Runs one operation on the data of the hub, as one transaction.</summary>
	/// <param name="operation">The operation, which gets the data of the hub and the time it runs at.</param>
	/// <param name="cancellationToken">A token to observe before the operation starts.</param>
	/// <returns>What the operation returns. A failure of the operation faults the task, as that of a database call does.</returns>
	private async Task<TResult> ExecuteAsync<TResult>(Func<InMemoryHub, DateTime, TResult> operation, CancellationToken cancellationToken)
	{
		// The await makes the method asynchronous, so that a refusal reaches the caller through the task and not as a
		// throw of the call itself. It completes at once.
		await Task.CompletedTask.ConfigureAwait(false);
		cancellationToken.ThrowIfCancellationRequested();

		lock (_database.Gate)
		{
			return operation(_database.GetHub(HubName), _timeProvider.GetUtcNow().UtcDateTime);
		}
	}

	/// <summary>Normalizes a timestamp of a caller to UTC, as the PostgreSQL store does: an unspecified kind is UTC.</summary>
	private static DateTime AsUtc(DateTime value) => value.Kind switch
	{
		DateTimeKind.Utc => value,
		DateTimeKind.Local => value.ToUniversalTime(),
		_ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
	};

	/// <inheritdoc cref="AsUtc(DateTime)" />
	private static DateTime? AsUtc(DateTime? value) => value is { } instant ? AsUtc(instant) : null;

	/// <summary>Tells whether a status is one an execution ends in.</summary>
	private static bool IsTerminal(WorkflowStatus status)
		=> status is WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Canceled or WorkflowStatus.Terminated;

	/// <summary>Tells whether an execution with this status can be run again from a task.</summary>
	private static bool CanRerun(WorkflowStatus status)
		=> status is WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Terminated;

	/// <summary>Reads the id of a message or of an approval notice.</summary>
	/// <exception cref="ArgumentException">The id is not one this store issued.</exception>
	private static Guid ParseId(string id, string parameterName)
		=> Guid.TryParse(id, out Guid parsed)
			? parsed
			: throw new ArgumentException("The id is not one this store issued.", parameterName);

	/// <summary>Reads the lock token of an operation that needs the lease.</summary>
	/// <exception cref="LeaseLostException">The token is not one this store issued.</exception>
	private static Guid ParseLockToken(string lockToken)
		=> Guid.TryParse(lockToken, out Guid token)
			? token
			: throw new LeaseLostException("The lock token is not one this store issued, so no lease is held under it.");
}
