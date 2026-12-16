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
		/// Attempts to acquire an additional exclusive session-level advisory lock identified by <paramref name="lockKey"/>
		/// on the connection already held by the advisory lock, returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if it was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.TryAcquireAdvisoryLockAsync(lockKey, cancellationToken);
		}

		/// <summary>
		/// Attempts to acquire an additional exclusive session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection already held by
		/// the advisory lock, returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if it was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.TryAcquireAdvisoryLockAsync(resourceType, resourceId, cancellationToken);
		}

		/// <summary>
		/// Attempts to acquire an additional shared session-level advisory lock identified by <paramref name="lockKey"/>
		/// on the connection already held by the advisory lock, returning immediately if unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if it was already held exclusively by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireSharedAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.TryAcquireSharedAdvisoryLockAsync(lockKey, cancellationToken);
		}

		/// <summary>
		/// Attempts to acquire an additional shared session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection already held by
		/// the advisory lock, returning immediately if unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if it was already held exclusively by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireSharedAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.TryAcquireSharedAdvisoryLockAsync(resourceType, resourceId, cancellationToken);
		}

		/// <summary>
		/// Attempts to acquire an exclusive transaction-scoped advisory lock identified by <paramref name="lockKey"/>
		/// on the connection held by the advisory lock, returning immediately if unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns a tuple of <c>Lock</c> and <c>Acquired</c>. When the advisory lock already is
		/// an <see cref="AdvisoryTransactionLock"/>, <c>Lock</c> is that same instance, whether the attempt succeeded or not, and
		/// <c>Acquired</c> says which. Otherwise <c>Lock</c> is a new transaction lock with <c>Acquired</c> <see langword="true"/>,
		/// or <see langword="null"/> with <c>Acquired</c> <see langword="false"/> when the lock was refused.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public async Task<(AdvisoryTransactionLock? Lock, bool Acquired)> TryAcquireAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				bool lockAcquired = await transactionLock.Transaction.TryAcquireAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				return (transactionLock, lockAcquired);
			}
			AdvisoryTransactionLock? newLock = await advisoryLock.Connection.TryAcquireAdvisoryTransactionLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
			return (newLock, newLock is not null);
		}

		/// <summary>
		/// Attempts to acquire an exclusive transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection held by
		/// the advisory lock, returning immediately if unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns a tuple of <c>Lock</c> and <c>Acquired</c>. When the advisory lock already is
		/// an <see cref="AdvisoryTransactionLock"/>, <c>Lock</c> is that same instance, whether the attempt succeeded or not, and
		/// <c>Acquired</c> says which. Otherwise <c>Lock</c> is a new transaction lock with <c>Acquired</c> <see langword="true"/>,
		/// or <see langword="null"/> with <c>Acquired</c> <see langword="false"/> when the lock was refused.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public async Task<(AdvisoryTransactionLock? Lock, bool Acquired)> TryAcquireAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				bool lockAcquired = await transactionLock.Transaction.TryAcquireAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				return (transactionLock, lockAcquired);
			}
			AdvisoryTransactionLock? newLock = await advisoryLock.Connection.TryAcquireAdvisoryTransactionLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
			return (newLock, newLock is not null);
		}

		/// <summary>
		/// Attempts to acquire a shared transaction-scoped advisory lock identified by <paramref name="lockKey"/>
		/// on the connection held by the advisory lock, returning immediately if unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns a tuple of <c>Lock</c> and <c>Acquired</c>. When the advisory lock already is
		/// an <see cref="AdvisoryTransactionLock"/>, <c>Lock</c> is that same instance, whether the attempt succeeded or not, and
		/// <c>Acquired</c> says which. Otherwise <c>Lock</c> is a new transaction lock with <c>Acquired</c> <see langword="true"/>,
		/// or <see langword="null"/> with <c>Acquired</c> <see langword="false"/> when the lock was refused.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public async Task<(AdvisoryTransactionLock? Lock, bool Acquired)> TryAcquireSharedAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				bool lockAcquired = await transactionLock.Transaction.TryAcquireSharedAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				return (transactionLock, lockAcquired);
			}
			AdvisoryTransactionLock? newLock = await advisoryLock.Connection.TryAcquireSharedAdvisoryTransactionLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
			return (newLock, newLock is not null);
		}

		/// <summary>
		/// Attempts to acquire a shared transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection held by
		/// the advisory lock, returning immediately if unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns a tuple of <c>Lock</c> and <c>Acquired</c>. When the advisory lock already is
		/// an <see cref="AdvisoryTransactionLock"/>, <c>Lock</c> is that same instance, whether the attempt succeeded or not, and
		/// <c>Acquired</c> says which. Otherwise <c>Lock</c> is a new transaction lock with <c>Acquired</c> <see langword="true"/>,
		/// or <see langword="null"/> with <c>Acquired</c> <see langword="false"/> when the lock was refused.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public async Task<(AdvisoryTransactionLock? Lock, bool Acquired)> TryAcquireSharedAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				bool lockAcquired = await transactionLock.Transaction.TryAcquireSharedAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				return (transactionLock, lockAcquired);
			}
			AdvisoryTransactionLock? newLock = await advisoryLock.Connection.TryAcquireSharedAdvisoryTransactionLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
			return (newLock, newLock is not null);
		}
	}
#pragma warning restore CA1034, RCS1263
}
