// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

public static partial class AdvisoryLockExtensions
{
	// CA1034 fires on the compiler-generated wrapper type behind every extension(...) block; RCS1263 does not
	// recognize a <param> tag on the extension's own receiver parameter. Both are false positives specific to
	// this C# 14 syntax, not yet understood by these analyzer versions.
#pragma warning disable CA1034, RCS1263
	extension(AdvisoryLock advisoryLock)
	{
		/// <summary>
		/// Acquires an additional exclusive session-level advisory lock identified by <paramref name="lockKey"/>
		/// on the connection already held by the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The acquired lock is tracked on the same connection and released when the <see cref="AdvisoryLock"/> is disposed.</para>
		/// </remarks>
		public Task AcquireAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.AcquireAdvisoryLockAsync(lockKey, cancellationToken);
		}

		/// <summary>
		/// Acquires an additional exclusive session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection already held by
		/// the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The acquired lock is tracked on the same connection and released when the <see cref="AdvisoryLock"/> is disposed.</para>
		/// </remarks>
		public Task AcquireAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.AcquireAdvisoryLockAsync(resourceType, resourceId, cancellationToken);
		}

		/// <summary>
		/// Acquires an additional shared session-level advisory lock identified by <paramref name="lockKey"/>
		/// on the connection already held by the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The acquired lock is tracked on the same connection and released when the <see cref="AdvisoryLock"/> is disposed.</para>
		/// </remarks>
		public Task AcquireSharedAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.AcquireSharedAdvisoryLockAsync(lockKey, cancellationToken);
		}

		/// <summary>
		/// Acquires an additional shared session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection already held by
		/// the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The acquired lock is tracked on the same connection and released when the <see cref="AdvisoryLock"/> is disposed.</para>
		/// </remarks>
		public Task AcquireSharedAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.AcquireSharedAdvisoryLockAsync(resourceType, resourceId, cancellationToken);
		}

		/// <summary>
		/// Acquires an exclusive transaction-scoped advisory lock identified by <paramref name="lockKey"/>
		/// on the connection held by the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the <see cref="AdvisoryTransactionLock"/> holding the acquired lock.
		/// If the advisory lock is already an <see cref="AdvisoryTransactionLock"/>, that instance is returned directly;
		/// otherwise a new <see cref="AdvisoryTransactionLock"/> is returned.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The lock is automatically released by PostgreSQL when the transaction commits or rolls back.</para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				await transactionLock.Transaction.AcquireAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				return transactionLock;
			}
			return await advisoryLock.Connection.AcquireAdvisoryTransactionLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Acquires an exclusive transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection held by
		/// the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the <see cref="AdvisoryTransactionLock"/> holding the acquired lock.
		/// If the advisory lock is already an <see cref="AdvisoryTransactionLock"/>, that instance is returned directly;
		/// otherwise a new <see cref="AdvisoryTransactionLock"/> is returned.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The lock is automatically released by PostgreSQL when the transaction commits or rolls back.</para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				await transactionLock.Transaction.AcquireAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				return transactionLock;
			}
			return await advisoryLock.Connection.AcquireAdvisoryTransactionLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Acquires a shared transaction-scoped advisory lock identified by <paramref name="lockKey"/>
		/// on the connection held by the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the <see cref="AdvisoryTransactionLock"/> holding the acquired lock.
		/// If the advisory lock is already an <see cref="AdvisoryTransactionLock"/>, that instance is returned directly;
		/// otherwise a new <see cref="AdvisoryTransactionLock"/> is returned.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The lock is automatically released by PostgreSQL when the transaction commits or rolls back.</para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireSharedAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				await transactionLock.Transaction.AcquireSharedAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				return transactionLock;
			}
			return await advisoryLock.Connection.AcquireSharedAdvisoryTransactionLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Acquires a shared transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection held by
		/// the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the <see cref="AdvisoryTransactionLock"/> holding the acquired lock.
		/// If the advisory lock is already an <see cref="AdvisoryTransactionLock"/>, that instance is returned directly;
		/// otherwise a new <see cref="AdvisoryTransactionLock"/> is returned.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The lock is automatically released by PostgreSQL when the transaction commits or rolls back.</para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireSharedAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				await transactionLock.Transaction.AcquireSharedAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				return transactionLock;
			}
			return await advisoryLock.Connection.AcquireSharedAdvisoryTransactionLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
		}
	}
#pragma warning restore CA1034, RCS1263
}
