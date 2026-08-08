// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

/// <summary>
/// Represents a PostgreSQL transaction-scoped advisory lock that is automatically released by the server
/// when the associated transaction ends (commits or rolls back).
/// </summary>
/// <remarks>
/// <para>
/// Transaction-level advisory locks are acquired via <c>pg_advisory_xact_lock</c> and are automatically
/// released by PostgreSQL at the end of the transaction. You must still commit or roll back the
/// transaction explicitly via <see cref="CommitAsync"/> or <see cref="RollbackAsync(CancellationToken)"/>
/// and then dispose this instance to close the underlying connection.
/// </para>
/// <para>
/// Disposal does not throw when it cannot release the advisory locks of the session: by then the transaction is over, committed,
/// rolled back, or rolled back by the disposal, and a failure there would report committed work as failed or hide the exception
/// already in flight. The failure is recorded with <see cref="System.Diagnostics.Trace"/>.
/// </para>
/// <para>
/// When the server refuses the release on a usable session, a lock taken through a data source clears the pool of that data source,
/// so that no pooled connection keeps the lock. A lock taken on a connection that you opened from a data source yourself cannot reach
/// that pool: call <see cref="NpgsqlDataSource.Clear"/> on the data source when the warning appears.
/// </para>
/// <para>
/// Use <see cref="AdvisoryLock"/> when you need a session-level lock that is not bound to a transaction.
/// </para>
/// </remarks>
public sealed class AdvisoryTransactionLock : AdvisoryLock
{
	/// <summary>Tracks whether this instance has already been disposed.</summary>
	private bool _disposedValue;

	/// <inheritdoc/>
	private protected override bool IgnoresReleaseFailure => true;

	/// <summary>
	/// Gets the <see cref="NpgsqlTransaction"/> under which the advisory lock was acquired.
	/// </summary>
	/// <value>The active <see cref="NpgsqlTransaction"/> associated with this lock.</value>
	internal NpgsqlTransaction Transaction
	{
		get
		{
			ObjectDisposedException.ThrowIf(_disposedValue, this);
			return field;
		}
	}

	/// <summary>
	/// Initializes a new instance of <see cref="AdvisoryTransactionLock"/> with the specified transaction.
	/// </summary>
	/// <param name="transaction">The active <see cref="NpgsqlTransaction"/> to associate with this lock.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="transaction"/> is <see langword="null"/>.</exception>
	internal AdvisoryTransactionLock(NpgsqlTransaction transaction) : base(RequireConnection(transaction))
	{
		Transaction = transaction;
	}

	/// <summary>
	/// Validates the transaction before the base constructor is given its connection.
	/// </summary>
	/// <param name="transaction">The transaction to validate.</param>
	/// <returns>The connection of the transaction.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="transaction"/> is <see langword="null"/>.</exception>
	private static NpgsqlConnection RequireConnection(NpgsqlTransaction transaction)
	{
		ArgumentNullException.ThrowIfNull(transaction);

		// A completed transaction has no connection; the base constructor rejects that null.
		return transaction.Connection!;
	}

	/// <summary>
	/// Gets the isolation level of the underlying transaction.
	/// </summary>
	/// <value>The <see cref="System.Data.IsolationLevel"/> of the current transaction.</value>
	public IsolationLevel IsolationLevel
	{
		get
		{
			ObjectDisposedException.ThrowIf(_disposedValue, this);
			return Transaction.IsolationLevel;
		}
	}

	/// <summary>
	/// Gets a value indicating whether this transaction supports savepoints.
	/// </summary>
	/// <value><see langword="true"/> if the transaction supports savepoints; otherwise, <see langword="false"/>.</value>
	public bool SupportsSavepoints
	{
		get
		{
			ObjectDisposedException.ThrowIf(_disposedValue, this);
			return Transaction.SupportsSavepoints;
		}
	}

	/// <summary>
	/// Commits the underlying transaction asynchronously, which also releases the transaction-scoped advisory lock.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous commit operation.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public Task CommitAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposedValue, this);
		return Transaction.CommitAsync(cancellationToken);
	}

	/// <summary>
	/// Rolls back the underlying transaction asynchronously, which also releases the transaction-scoped advisory lock.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous rollback operation.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public Task RollbackAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposedValue, this);
		return Transaction.RollbackAsync(cancellationToken);
	}

	/// <summary>
	/// Creates a savepoint with the specified name in the current transaction.
	/// </summary>
	/// <param name="name">The name to assign to the savepoint.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous savepoint creation operation.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public Task SaveAsync(string name, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposedValue, this);
		return Transaction.SaveAsync(name, cancellationToken);
	}

	/// <summary>
	/// Rolls back the current transaction to the savepoint with the specified name.
	/// </summary>
	/// <param name="name">The name of the savepoint to roll back to.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous rollback-to-savepoint operation.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public Task RollbackAsync(string name, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposedValue, this);
		return Transaction.RollbackAsync(name, cancellationToken);
	}

	/// <summary>
	/// Releases the savepoint with the specified name from the current transaction.
	/// </summary>
	/// <param name="name">The name of the savepoint to release.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous release operation.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public Task ReleaseAsync(string name, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposedValue, this);
		return Transaction.ReleaseAsync(name, cancellationToken);
	}

	/// <inheritdoc/>
	protected override async ValueTask DisposeAsync(bool disposing)
	{
		if (!_disposedValue && disposing)
		{
			await Transaction.DisposeAsync().ConfigureAwait(false);
		}

		await base.DisposeAsync(disposing).ConfigureAwait(false);
		_disposedValue = true;
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (!_disposedValue && disposing)
		{
			Transaction.Dispose();
		}

		base.Dispose(disposing);
		_disposedValue = true;
	}
}
