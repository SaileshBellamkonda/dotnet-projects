// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

public static partial class NpgsqlConnectionExtensions
{
	// CA1034 fires on the compiler-generated wrapper type behind every extension(...) block; RCS1263 does not
	// recognize a <param> tag on the extension's own receiver parameter. Both are false positives specific to
	// this C# 14 syntax, not yet understood by these analyzer versions.
#pragma warning disable CA1034, RCS1263
	extension(NpgsqlConnection connection)
	{
		/// <summary>
		/// Releases the exclusive session-level advisory lock identified by <paramref name="lockKey"/> on the connection.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock to release.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was released;
		/// <see langword="false"/> if the lock was not held.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_unlock</c>.</para>
		/// </remarks>
		public Task<bool> ReleaseAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteScalarAsync<bool>(
					"SELECT pg_advisory_unlock(@key)",
					parameterConfigurator: parameters => parameters.AddWithValue("key", lockKey),
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Releases the exclusive session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was released;
		/// <see langword="false"/> if the lock was not held.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_unlock</c>.</para>
		/// </remarks>
		public Task<bool> ReleaseAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteScalarAsync<bool>(
					"SELECT pg_advisory_unlock(@key1, @key2)",
					parameterConfigurator: parameters =>
					{
						parameters.AddWithValue("key1", resourceType);
						parameters.AddWithValue("key2", resourceId);
					},
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Releases all session-level advisory locks held on the connection.
		/// </summary>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when all advisory locks have been released.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_unlock_all()</c>, which releases every advisory lock held by the current session.</para>
		/// </remarks>
		public Task ReleaseAllAdvisoryLocksAsync(
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteNonQueryAsync(
					"SELECT pg_advisory_unlock_all()",
					parameterConfigurator: null,
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Releases the shared session-level advisory lock identified by <paramref name="lockKey"/> on the connection.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the shared advisory lock to release.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was released;
		/// <see langword="false"/> if the lock was not held.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_unlock_shared</c>.</para>
		/// </remarks>
		public Task<bool> ReleaseSharedAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteScalarAsync<bool>(
					"SELECT pg_advisory_unlock_shared(@key)",
					parameterConfigurator: parameters => parameters.AddWithValue("key", lockKey),
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Releases the shared session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was released;
		/// <see langword="false"/> if the lock was not held.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_unlock_shared</c>.</para>
		/// </remarks>
		public Task<bool> ReleaseSharedAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteScalarAsync<bool>(
					"SELECT pg_advisory_unlock_shared(@key1, @key2)",
					parameterConfigurator: parameters =>
					{
						parameters.AddWithValue("key1", resourceType);
						parameters.AddWithValue("key2", resourceId);
					},
					cancellationToken: cancellationToken
				);
		}
	}
#pragma warning restore CA1034, RCS1263
}
