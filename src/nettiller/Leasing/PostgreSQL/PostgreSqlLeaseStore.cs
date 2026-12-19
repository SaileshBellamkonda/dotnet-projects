// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.PostgreSQL;

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>
/// An <see cref="IDeviceLeaseStore"/> that keeps its grants in a PostgreSQL database, so that the session limit of a device holds across every worker process that uses the database.
/// </summary>
/// <remarks>
/// <para>
/// The routines of the <c>nettiller</c> schema decide capacity, expiry and the fencing token inside the database, and every time is the clock of the database, so the clocks of the workers do not have to agree. Run the
/// scripts of <c>database/postgresql/core</c> and then of <c>database/postgresql/nettiller</c> before the store is used, and grant the role of the application the right to execute the routines
/// (docs/guide/database-setup.md).
/// </para>
/// <para>
/// Each call takes a connection from the data source, runs one routine in a <c>READ COMMITTED</c> transaction of its own and commits it, whatever isolation the database or the role has as its default. The store is
/// safe for concurrent calls and does not dispose the data source.
/// </para>
/// </remarks>
public sealed class PostgreSqlLeaseStore : IDeviceLeaseStore
{
	internal const int REQUIRED_VERSION = 1;

	private const string CALL_FAILED_MESSAGE = "The PostgreSQL lease store could not complete the call.";

	private const string RIGHT_MISSING_MESSAGE = "The database refused the PostgreSQL lease store for a missing right. Grant its role USAGE on the schema nettiller and EXECUTE on nettiller.get_version(), "
		+ "nettiller.fn_try_acquire_lease, nettiller.fn_renew_lease and nettiller.sp_release_lease, as docs/guide/database-setup.md says.";

	private const string ACQUIRE_STATEMENT = "SELECT status, fence_token, slots, retry_after_ms FROM nettiller.fn_try_acquire_lease($1, $2, $3, $4)";

	private const string RENEW_STATEMENT = "SELECT nettiller.fn_renew_lease($1, $2)";

	private const string RELEASE_STATEMENT = "CALL nettiller.sp_release_lease($1, $2)";

	private const string SCHEMA = "nettiller";

	private static readonly TimeSpan _inDoubtReleaseLimit = TimeSpan.FromSeconds(5);

	private readonly NpgsqlDataSource _dataSource;

	private volatile bool _schemaVerified;

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlLeaseStore"/> class.</summary>
	/// <param name="dataSource">The database that holds the leases. The store does not dispose it.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dataSource"/> is <see langword="null"/>.</exception>
	public PostgreSqlLeaseStore(NpgsqlDataSource dataSource)
	{
		ArgumentNullException.ThrowIfNull(dataSource);

		_dataSource = dataSource;
	}

	/// <summary>Asks for the slots of a device without waiting for them.</summary>
	/// <param name="claim">What to take.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the grant, or busy with the time until the earliest grant of the key lapses when the claim does not fit.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="claim"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="claim"/> is not valid; see <see cref="DeviceLeaseClaim.Validate"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled; nothing is taken then.</exception>
	/// <exception cref="DeviceLeaseStoreException">The database could not be reached or refused the call, or its schema is missing or too old.</exception>
	/// <remarks>
	/// <para>
	/// The database keeps the time-to-live in whole milliseconds, rounded up.
	/// </para>
	/// <para>
	/// A claim whose commit fails, as when the connection is lost at that point, may have been made although the call fails. The store then releases the grant on a new connection, for at most five seconds, before the failure reaches the caller. When
	/// that release fails too, the slots lapse by their time-to-live.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public async ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(claim);
		IReadOnlyList<string> problems = claim.Validate();
		if (problems.Count > 0)
		{
			throw new ArgumentException("The lease claim is invalid: " + string.Join(" ", problems), nameof(claim));
		}

		cancellationToken.ThrowIfCancellationRequested();

		// The grant is read before the commit, so a failed commit leaves a grant whose fencing token is known.
		DeviceLeaseGrant? read = null;
		try
		{
			return await CallAsync(
				ACQUIRE_STATEMENT,
				[
					new NpgsqlParameter<string> { TypedValue = claim.Key },
					new NpgsqlParameter<int> { TypedValue = claim.Slots },
					new NpgsqlParameter<int> { TypedValue = claim.Capacity },
					new NpgsqlParameter<long> { TypedValue = WholeMillisecondsOf(claim.Ttl) },
				],
				async (command, token) =>
				{
					DeviceLeaseAcquisition answer = await ReadAcquisitionAsync(command, claim, token).ConfigureAwait(false);
					read = answer.Grant;
					return answer;
				},
				cancellationToken).ConfigureAwait(false);
		}
		catch (Exception failure) when (read is not null && failure is not OutOfMemoryException)
		{
			await ReleaseInDoubtAsync(read).ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Extends a grant by its time-to-live, counted from now on the clock of the database.</summary>
	/// <param name="grant">The grant to renew.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the grant was extended; <see langword="false"/> when it lapsed, was released, or its slots went to another holder.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="grant"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	/// <exception cref="DeviceLeaseStoreException">The database could not be reached or refused the call, or its schema is missing or too old.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public async ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(grant);
		cancellationToken.ThrowIfCancellationRequested();

		return await CallAsync(
			RENEW_STATEMENT,
			[new NpgsqlParameter<string> { TypedValue = grant.Key }, new NpgsqlParameter<long> { TypedValue = grant.FenceToken }],
			static async (command, token) => await command.ExecuteScalarAsync(token).ConfigureAwait(false) is true,
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Gives the slots of a grant back.</summary>
	/// <param name="grant">The grant to release.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the slots are free. Releasing a grant that was released or lapsed changes nothing.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="grant"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	/// <exception cref="DeviceLeaseStoreException">The database could not be reached or refused the call, or its schema is missing or too old.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public async ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(grant);
		cancellationToken.ThrowIfCancellationRequested();

		_ = await CallAsync(
			RELEASE_STATEMENT,
			[new NpgsqlParameter<string> { TypedValue = grant.Key }, new NpgsqlParameter<long> { TypedValue = grant.FenceToken }],
			static (command, token) => command.ExecuteNonQueryAsync(token),
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Checks that the database holds the <c>nettiller</c> schema at the version the store needs.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the schema is known to be good enough.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	/// <exception cref="DeviceLeaseStoreException">The database could not be reached or refused the question, or the schema is missing or too old, and the message then names the scripts to run, or the role lacks a right, and the message then names the rights the store needs.</exception>
	/// <remarks>
	/// <para>
	/// The check asks for the version of the schema only, so a role that may read it and lacks <c>EXECUTE</c> on another routine passes it; the first call of that routine then fails with the message that names the rights.
	/// </para>
	/// <para>
	/// The first call of the store runs this check by itself, and a check that succeeded is not repeated. A host that wants a database that is not ready to fail its start calls it at start: resolve
	/// <see cref="IDeviceLeaseStore"/> and cast it to this class. A lease coordinator reports any failure of the store with a fixed message, so this is also where the reason is to be read.
	/// </para>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public async Task EnsureSchemaAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (_schemaVerified)
		{
			return;
		}

		try
		{
			NpgsqlConnection connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
			await using (connection.ConfigureAwait(false))
			{
				await VerifySchemaAsync(connection, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (NpgsqlException exception)
		{
			throw Failed(exception, cancellationToken);
		}
	}

	// Gives back a grant whose commit is in doubt. The routine takes the lock of the key, which the transaction of the claim holds until it ends, so the release comes after it: it removes a grant that was committed and finds nothing for one that
	// was rolled back. The fencing token is from a sequence, so the release cannot meet another grant.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The failure of the claim is what the caller is told; a release that fails too leaves the grant to lapse by its time-to-live.")]
	private async ValueTask ReleaseInDoubtAsync(DeviceLeaseGrant grant)
	{
		using CancellationTokenSource limit = new(_inDoubtReleaseLimit);
		try
		{
			await ReleaseAsync(grant, limit.Token).ConfigureAwait(false);
		}
		catch (Exception failure) when (failure is not OutOfMemoryException)
		{
			// Swallowed on purpose: see above.
		}
	}

	// Whole milliseconds, rounded up, so that a positive time-to-live is never zero; the routine caps what its interval cannot hold.
	private static long WholeMillisecondsOf(TimeSpan ttl) => (ttl.Ticks / TimeSpan.TicksPerMillisecond) + (ttl.Ticks % TimeSpan.TicksPerMillisecond == 0 ? 0 : 1);

	private static async Task<DeviceLeaseAcquisition> ReadAcquisitionAsync(NpgsqlCommand command, DeviceLeaseClaim claim, CancellationToken cancellationToken)
	{
		NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
		await using (reader.ConfigureAwait(false))
		{
			// The routine answers with one row, always.
			_ = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
			if (string.Equals(reader.GetString(0), "granted", StringComparison.Ordinal))
			{
				DeviceLeaseGrant grant = new() { Key = claim.Key, FenceToken = reader.GetInt64(1), Slots = reader.GetInt32(2), Ttl = claim.Ttl };
				return new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Granted, Grant = grant };
			}

			long milliseconds = Math.Min(reader.GetInt64(3), TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerMillisecond);
			return new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Busy, RetryAfter = TimeSpan.FromTicks(milliseconds * TimeSpan.TicksPerMillisecond) };
		}
	}

	// A call the caller cancelled stays a cancellation, whatever the database answered with.
	private static Exception Failed(NpgsqlException exception, CancellationToken cancellationToken) =>
		cancellationToken.IsCancellationRequested
			? new OperationCanceledException("The call to the lease store was cancelled.", exception, cancellationToken)
			: new DeviceLeaseStoreException(exception is PostgresException { SqlState: PostgresErrorCodes.InsufficientPrivilege } ? RIGHT_MISSING_MESSAGE : CALL_FAILED_MESSAGE, exception);

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The statements are the constants of this class; every value is a parameter.")]
	private async Task<T> CallAsync<T>(string statement, NpgsqlParameter[] parameters, Func<NpgsqlCommand, CancellationToken, Task<T>> execute, CancellationToken cancellationToken)
	{
		try
		{
			NpgsqlConnection connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
			await using (connection.ConfigureAwait(false))
			{
				await VerifySchemaAsync(connection, cancellationToken).ConfigureAwait(false);

				// READ COMMITTED whatever the default is: a claim refuses any other level, and under a stricter one a renewal or a release can fail to serialize.
				NpgsqlTransaction transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
				await using (transaction.ConfigureAwait(false))
				{
					NpgsqlCommand command = new(statement, connection, transaction);
					await using (command.ConfigureAwait(false))
					{
						command.Parameters.AddRange(parameters);
						T result = await execute(command, cancellationToken).ConfigureAwait(false);

						// Not cancellable: a commit that is cancelled may still have happened, and would leave a lease whose grant nobody has.
						await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
						return result;
					}
				}
			}
		}
		catch (NpgsqlException exception)
		{
			throw Failed(exception, cancellationToken);
		}
	}

	// Npgsql does not observe the token while a connection handshake is pending; WaitAsync does. A connection that opens after the caller gave up goes straight back.
	[SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The task is the open that this method started.")]
	private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
	{
		Task<NpgsqlConnection> opening = _dataSource.OpenConnectionAsync(cancellationToken).AsTask();
		try
		{
			return await opening.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			_ = opening.ContinueWith(
				static task =>
				{
					if (task.IsCompletedSuccessfully)
					{
						task.Result.Dispose();
					}
					else
					{
						_ = task.Exception;
					}
				},
				CancellationToken.None,
				TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);
			throw;
		}
	}

	private async Task VerifySchemaAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
	{
		if (_schemaVerified)
		{
			return;
		}

		(int version, PostgresException? missing) = await PostgreSqlSchema.ReadVersionAsync(connection, SCHEMA, cancellationToken).ConfigureAwait(false);
		if (version < REQUIRED_VERSION)
		{
			string message = PostgreSqlSchema.OutdatedMessage(SCHEMA, version, REQUIRED_VERSION, "lease store");

			throw missing is null ? new DeviceLeaseStoreException(message) : new DeviceLeaseStoreException(message, missing);
		}

		_schemaVerified = true;
	}
}
