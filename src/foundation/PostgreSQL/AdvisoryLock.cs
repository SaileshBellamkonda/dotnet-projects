// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Data.Common;
using System.Diagnostics;

namespace GoldBull.PostgreSQL;

/// <summary>
/// Represents a PostgreSQL session-level advisory lock that is held for the lifetime of the underlying
/// <see cref="NpgsqlConnection"/> and released when this instance is disposed.
/// </summary>
/// <remarks>
/// <para>
/// Session-level advisory locks are acquired via <c>pg_advisory_lock</c> and remain active until
/// explicitly released or the database session ends.
/// Dispose this instance to release every advisory lock of the session and return the connection to the pool.
/// </para>
/// <para>
/// The release is explicit because returning a connection to the pool does not end its session: Npgsql resets a pooled
/// connection only when it is next used, and not at all with <c>No Reset On Close</c>.
/// </para>
/// <para>
/// A release that fails is reported by the disposal, after the connection is disposed. When the server refused the release on a session
/// that stays usable, the data source of the lock is cleared as well, so that no pooled connection keeps the lock.
/// </para>
/// <para>
/// Use <see cref="AdvisoryTransactionLock"/> when the lock lifetime should be scoped to a
/// transaction rather than the session.
/// </para>
/// </remarks>
public class AdvisoryLock : IAsyncDisposable, IDisposable
{
	/// <summary>Tracks whether this instance has already been disposed.</summary>
	private bool _disposedValue;

	/// <summary>
	/// Gets the underlying <see cref="NpgsqlConnection"/> that holds this advisory lock.
	/// </summary>
	/// <value>The open <see cref="NpgsqlConnection"/> used to hold the lock.</value>
	internal NpgsqlConnection Connection
	{
		get
		{
			ObjectDisposedException.ThrowIf(_disposedValue, this);
			return field;
		}
	}

	/// <summary>Gets or sets the data source the connection came from, when the lock opened the connection itself.</summary>
	/// <value>The data source, or <see langword="null"/> for a lock on a connection of the caller.</value>
	internal NpgsqlDataSource? OwningDataSource { get; set; }

	/// <summary>
	/// Initializes a new instance of <see cref="AdvisoryLock"/> using an already-open connection.
	/// </summary>
	/// <param name="connection">The open <see cref="NpgsqlConnection"/> on which the advisory lock was acquired.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="connection"/> is <see langword="null"/>.</exception>
	internal AdvisoryLock(NpgsqlConnection connection)
	{
		ArgumentNullException.ThrowIfNull(connection);
		Connection = connection;
	}

	/// <summary>Gets a value indicating whether disposal records a failed release instead of throwing it.</summary>
	/// <value><see langword="false"/> for a session lock, whose release is what its disposal is for.</value>
	private protected virtual bool IgnoresReleaseFailure => false;

	/// <summary>
	/// Determines whether the advisory locks must be released explicitly before the connection is disposed.
	/// </summary>
	/// <param name="connection">The connection that holds the locks.</param>
	/// <returns>
	/// <see langword="true"/> when the connection is still usable; <see langword="false"/> when it is closed or broken, so that its
	/// session, and the locks with it, has ended.
	/// </returns>
	private static bool MustReleaseBeforeDispose(NpgsqlConnection connection)
		=> connection.State is not ConnectionState.Closed and not ConnectionState.Broken;

	/// <summary>
	/// Releases every advisory lock held by the session, without blocking on an asynchronous operation.
	/// </summary>
	private void ReleaseAllAdvisoryLocks()
	{
		using NpgsqlCommand command = Connection.CreateCommand();
		command.CommandText = "SELECT pg_advisory_unlock_all()";
		command.ExecuteNonQuery();
	}

	/// <summary>
	/// Deals with a failed release before the connection is disposed.
	/// </summary>
	/// <param name="connection">The connection that holds the locks.</param>
	/// <param name="exception">The failure of the release.</param>
	/// <returns><see langword="true"/> when the failure was recorded and is not to be thrown.</returns>
	private bool HandleReleaseFailure(NpgsqlConnection connection, Exception exception)
	{
		// The session survived the refusal, so it still holds its locks: it must not serve anybody else.
		if (exception is PostgresException && MustReleaseBeforeDispose(connection))
		{
			if (OwningDataSource is { } dataSource)
			{
				dataSource.Clear();
			}
			else
			{
				// Reaches the pool of a connection that was created from a connection string, not from a data source.
				NpgsqlConnection.ClearPool(connection);
			}
		}

		if (!IgnoresReleaseFailure)
		{
			return false;
		}

		Trace.TraceWarning("The advisory locks of a completed transaction lock could not be released: {0}", exception.Message);
		return true;
	}

	/// <summary>
	/// Asynchronously releases the resources held by this <see cref="AdvisoryLock"/> instance.
	/// </summary>
	/// <param name="disposing">
	/// <see langword="true"/> to release both managed and unmanaged resources;
	/// <see langword="false"/> to release only unmanaged resources.
	/// </param>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous dispose operation.</returns>
	/// <remarks>
	/// <para>
	/// When <paramref name="disposing"/> is <see langword="true"/>, every advisory lock of the session is released and the
	/// underlying <see cref="NpgsqlConnection"/> is closed and disposed. The connection is disposed even when the release
	/// fails. A session lock then throws the failure; an <see cref="AdvisoryTransactionLock"/> records it with
	/// <see cref="Trace.TraceWarning(string, object?[])"/> and does not throw.
	/// </para>
	/// </remarks>
	protected virtual async ValueTask DisposeAsync(bool disposing)
	{
		if (!_disposedValue)
		{
			if (disposing)
			{
				// Returning the connection to the pool keeps its session, so the locks are released explicitly.
				NpgsqlConnection connection = Connection;
				try
				{
					if (MustReleaseBeforeDispose(connection))
					{
						await this.ReleaseAllAdvisoryLocksAsync().ConfigureAwait(false);
					}
				}
				catch (Exception exception) when (exception is DbException or InvalidOperationException)
				{
					if (!HandleReleaseFailure(connection, exception))
					{
						throw;
					}
				}
				finally
				{
					_disposedValue = true;
					await connection.DisposeAsync().ConfigureAwait(false);
				}
			}

			_disposedValue = true;
		}
	}

	/// <summary>
	/// Releases the resources held by this <see cref="AdvisoryLock"/> instance.
	/// </summary>
	/// <param name="disposing">
	/// <see langword="true"/> to release both managed and unmanaged resources;
	/// <see langword="false"/> to release only unmanaged resources.
	/// </param>
	/// <remarks>
	/// <para>
	/// When <paramref name="disposing"/> is <see langword="true"/>, every advisory lock of the session is released and the
	/// underlying <see cref="NpgsqlConnection"/> is closed and disposed. The connection is disposed even when the release
	/// fails. A session lock then throws the failure; an <see cref="AdvisoryTransactionLock"/> records it with
	/// <see cref="Trace.TraceWarning(string, object?[])"/> and does not throw.
	/// </para>
	/// </remarks>
	protected virtual void Dispose(bool disposing)
	{
		if (!_disposedValue)
		{
			if (disposing)
			{
				// Returning the connection to the pool keeps its session, so the locks are released explicitly.
				NpgsqlConnection connection = Connection;
				try
				{
					if (MustReleaseBeforeDispose(connection))
					{
						ReleaseAllAdvisoryLocks();
					}
				}
				catch (Exception exception) when (exception is DbException or InvalidOperationException)
				{
					if (!HandleReleaseFailure(connection, exception))
					{
						throw;
					}
				}
				finally
				{
					_disposedValue = true;
					connection.Dispose();
				}
			}

			_disposedValue = true;
		}
	}

	/// <summary>
	/// Asynchronously releases the resources used by this <see cref="AdvisoryLock"/> instance,
	/// closing the underlying database connection and releasing the advisory lock.
	/// </summary>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous dispose operation.</returns>
	public async ValueTask DisposeAsync()
	{
		// Do not change this code. Put cleanup code in 'DisposeAsync(bool disposing)' method
		await DisposeAsync(disposing: true).ConfigureAwait(false);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Releases the resources used by this <see cref="AdvisoryLock"/> instance,
	/// closing the underlying database connection and releasing the advisory lock.
	/// </summary>
	public void Dispose()
	{
		// Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}
}
