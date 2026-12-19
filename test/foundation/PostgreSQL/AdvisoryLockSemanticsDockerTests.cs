// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Data;

namespace GoldBull.PostgreSQL;

/// <summary>
/// Tests of what the advisory lock methods grant and give back on a real PostgreSQL server: who else gets a key while it is held, and when it is
/// free again. Every case uses a key of its own.
/// </summary>
/// <param name="fixture">The shared PostgreSQL server.</param>
[Trait("Category", "Docker")]
[Collection(nameof(PostgreSqlCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code; no synchronization context has to be left.")]
public sealed class AdvisoryLockSemanticsDockerTests(PostgreSqlContainerFixture fixture)
{
	/// <summary>The resource type of every composite key the tests use.</summary>
	private const int RESOURCE_TYPE = 9;

	/// <summary>
	/// While a data source holds a key, another session gets it only when both ask for a shared lock, and disposing the lock frees it.
	/// </summary>
	[Theory]
	[MemberData(nameof(Variants))]
	public async Task ALockOfADataSource_ExcludesAccordingToItsModeAndIsFreedByDisposal(bool shared, bool composite, bool transactional)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(fixture.RequireConnectionString());
		await using NpgsqlConnection other = await dataSource.OpenConnectionAsync(cancellationToken);
		Key key = Key.New(composite);

		AdvisoryLock held = await key.AcquireAsync(dataSource, shared, transactional, cancellationToken);
		await using AdvisoryLock? second = await key.TryAcquireAsync(dataSource, shared, transactional, cancellationToken);

		Assert.Equal(shared, second is not null);
		Assert.False(await key.TryLockAsync(other, shared: false));
		await held.DisposeAsync();
		if (second is not null)
		{
			await second.DisposeAsync();
		}

		Assert.True(await key.TryLockAsync(other, shared: false));
	}

	/// <summary>
	/// A session lock taken on a connection is granted by the try method when free, refused when held, and freed by the matching release only.
	/// </summary>
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task ALockOfAConnection_IsFreedByTheReleaseOfItsMode(bool shared, bool composite)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(fixture.RequireConnectionString());
		await using NpgsqlConnection holder = await dataSource.OpenConnectionAsync(cancellationToken);
		await using NpgsqlConnection other = await dataSource.OpenConnectionAsync(cancellationToken);
		Key key = Key.New(composite);

		Assert.True(await key.TryLockAsync(holder, shared));
		Assert.False(await key.TryLockAsync(other, shared: false));
		Assert.False(await key.ReleaseAsync(holder, !shared));
		Assert.True(await key.ReleaseAsync(holder, shared));
		Assert.True(await key.TryLockAsync(other, shared: false));
	}

	/// <summary>
	/// Releasing all locks of a connection frees every key it holds.
	/// </summary>
	[Fact]
	public async Task ReleaseAllAdvisoryLocksAsync_FreesEveryKeyOfTheSession()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(fixture.RequireConnectionString());
		await using AdvisoryLock holder = await dataSource.AcquireAdvisoryLockAsync(Key.Next(), cancellationToken);
		await using NpgsqlConnection other = await dataSource.OpenConnectionAsync(cancellationToken);
		Key single = Key.New(composite: false);
		Key pair = Key.New(composite: true);
		await holder.AcquireAdvisoryLockAsync(single.Single, cancellationToken);
		await holder.AcquireSharedAdvisoryLockAsync(RESOURCE_TYPE, pair.Id, cancellationToken);

		await holder.ReleaseAllAdvisoryLocksAsync(cancellationToken);

		Assert.True(await single.TryLockAsync(other, shared: false));
		Assert.True(await pair.TryLockAsync(other, shared: false));
	}

	/// <summary>
	/// A lock taken through a lock object belongs to its session, and the matching release through the object frees it.
	/// </summary>
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task AFurtherKeyOfALockObject_IsHeldByItsSessionUntilReleased(bool shared, bool composite)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(fixture.RequireConnectionString());
		await using AdvisoryLock holder = await dataSource.AcquireAdvisoryLockAsync(Key.Next(), cancellationToken);
		await using NpgsqlConnection other = await dataSource.OpenConnectionAsync(cancellationToken);
		Key acquired = Key.New(composite);
		Key tried = Key.New(composite);

		await (composite
			? shared ? holder.AcquireSharedAdvisoryLockAsync(RESOURCE_TYPE, acquired.Id, cancellationToken) : holder.AcquireAdvisoryLockAsync(RESOURCE_TYPE, acquired.Id, cancellationToken)
			: shared ? holder.AcquireSharedAdvisoryLockAsync(acquired.Single, cancellationToken) : holder.AcquireAdvisoryLockAsync(acquired.Single, cancellationToken));
		bool granted = await (composite
			? shared ? holder.TryAcquireSharedAdvisoryLockAsync(RESOURCE_TYPE, tried.Id, cancellationToken) : holder.TryAcquireAdvisoryLockAsync(RESOURCE_TYPE, tried.Id, cancellationToken)
			: shared ? holder.TryAcquireSharedAdvisoryLockAsync(tried.Single, cancellationToken) : holder.TryAcquireAdvisoryLockAsync(tried.Single, cancellationToken));

		Assert.True(granted);
		foreach (Key key in new[] { acquired, tried })
		{
			Assert.False(await key.TryLockAsync(other, shared: false));
			bool released = await (composite
				? shared ? holder.ReleaseSharedAdvisoryLockAsync(RESOURCE_TYPE, key.Id, cancellationToken) : holder.ReleaseAdvisoryLockAsync(RESOURCE_TYPE, key.Id, cancellationToken)
				: shared ? holder.ReleaseSharedAdvisoryLockAsync(key.Single, cancellationToken) : holder.ReleaseAdvisoryLockAsync(key.Single, cancellationToken));
			Assert.True(released);
			Assert.True(await key.TryLockAsync(other, shared: false));
		}
	}

	/// <summary>
	/// A transaction lock asked of a lock object begins a transaction on its session, and a further one asked of that transaction lock joins it, so
	/// that the commit frees both keys.
	/// </summary>
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task TransactionLocksOfALockObject_ShareOneTransactionAndEndWithIt(bool shared, bool composite)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(fixture.RequireConnectionString());
		await using AdvisoryLock holder = await dataSource.AcquireAdvisoryLockAsync(Key.Next(), cancellationToken);
		await using NpgsqlConnection other = await dataSource.OpenConnectionAsync(cancellationToken);
		Key first = Key.New(composite);
		Key second = Key.New(composite);
		Key third = Key.New(composite);

		AdvisoryTransactionLock transactionLock = await first.AcquireTransactionAsync(holder, shared, cancellationToken);
		AdvisoryTransactionLock joined = await second.AcquireTransactionAsync(transactionLock, shared, cancellationToken);
		(AdvisoryTransactionLock? triedLock, bool acquired) = await third.TryAcquireTransactionAsync(transactionLock, shared, cancellationToken);

		Assert.Same(transactionLock, joined);
		Assert.Same(transactionLock, triedLock);
		Assert.True(acquired);
		foreach (Key key in new[] { first, second, third })
		{
			Assert.False(await key.TryLockAsync(other, shared: false));
		}

		await transactionLock.CommitAsync(cancellationToken);

		foreach (Key key in new[] { first, second, third })
		{
			Assert.True(await key.TryLockAsync(other, shared: false));
		}
	}

	/// <summary>
	/// A try for a transaction lock that another session holds grants nothing, through a lock object with or without a transaction.
	/// </summary>
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task ATransactionLockOfALockObject_IsNotGrantedWhileAnotherSessionHoldsTheKey(bool shared, bool composite)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(fixture.RequireConnectionString());
		await using AdvisoryLock holder = await dataSource.AcquireAdvisoryLockAsync(Key.Next(), cancellationToken);
		await using NpgsqlConnection other = await dataSource.OpenConnectionAsync(cancellationToken);
		Key key = Key.New(composite);
		Assert.True(await key.TryLockAsync(other, shared: false));

		(AdvisoryTransactionLock? refused, bool acquired) = await key.TryAcquireTransactionAsync(holder, shared, cancellationToken);

		Assert.Null(refused);
		Assert.False(acquired);

		AdvisoryTransactionLock transactionLock = await Key.New(composite).AcquireTransactionAsync(holder, shared, cancellationToken);
		(AdvisoryTransactionLock? same, bool granted) = await key.TryAcquireTransactionAsync(transactionLock, shared, cancellationToken);

		Assert.Same(transactionLock, same);
		Assert.False(granted);
		await transactionLock.RollbackAsync(cancellationToken);
	}

	/// <summary>
	/// A rollback to a savepoint frees the keys taken after it and keeps the ones taken before, and the transaction tells its isolation level.
	/// </summary>
	[Fact]
	public async Task RollbackToASavepoint_FreesOnlyTheKeysTakenAfterIt()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(fixture.RequireConnectionString());
		await using NpgsqlConnection other = await dataSource.OpenConnectionAsync(cancellationToken);
		Key before = Key.New(composite: false);
		Key after = Key.New(composite: false);
		await using AdvisoryTransactionLock transactionLock = await dataSource.AcquireAdvisoryTransactionLockAsync(before.Single, cancellationToken);

		Assert.True(transactionLock.SupportsSavepoints);
		Assert.Equal(IsolationLevel.ReadCommitted, transactionLock.IsolationLevel);
		await transactionLock.SaveAsync("point", cancellationToken);
		_ = await transactionLock.AcquireAdvisoryTransactionLockAsync(after.Single, cancellationToken);
		await transactionLock.RollbackAsync("point", cancellationToken);

		Assert.True(await after.TryLockAsync(other, shared: false));
		Assert.False(await before.TryLockAsync(other, shared: false));
		await transactionLock.ReleaseAsync("point", cancellationToken);
		_ = await Assert.ThrowsAsync<PostgresException>(() => transactionLock.RollbackAsync("point", cancellationToken));
	}

	/// <summary>
	/// A disposed lock object is refused.
	/// </summary>
	[Fact]
	public async Task ADisposedLock_IsRefused()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(fixture.RequireConnectionString());
		AdvisoryLock advisoryLock = await dataSource.AcquireAdvisoryLockAsync(Key.Next(), cancellationToken);
		AdvisoryTransactionLock transactionLock = await dataSource.AcquireAdvisoryTransactionLockAsync(Key.Next(), cancellationToken);
		await advisoryLock.DisposeAsync();
		await transactionLock.DisposeAsync();

		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => advisoryLock.ExecuteScalarAsync<int>("SELECT 1", cancellationToken: cancellationToken));
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => transactionLock.CommitAsync(cancellationToken));
		_ = Assert.Throws<ObjectDisposedException>(() => transactionLock.IsolationLevel);
	}

	/// <summary>Every mode, key form and scope of a lock.</summary>
	/// <returns>The combinations of shared, composite and transactional.</returns>
	public static TheoryData<bool, bool, bool> Variants()
		=> new MatrixTheoryData<bool, bool, bool>([false, true], [false, true], [false, true]);

	/// <summary>A lock key in one of its two forms, with the calls that take and give it back.</summary>
	/// <param name="Id">The number of the key.</param>
	/// <param name="Composite">Whether the key is the pair of <see cref="RESOURCE_TYPE"/> and <paramref name="Id"/> rather than one 64-bit number.</param>
	private sealed record Key(int Id, bool Composite)
	{
		/// <summary>The last number given out, above the keys the other classes of the collection write down.</summary>
		private static int _last = 700_000;

		/// <summary>The key in its 64-bit form.</summary>
		public long Single => Id;

		/// <summary>Gives a number no other case uses.</summary>
		/// <returns>The number.</returns>
		public static int Next() => Interlocked.Increment(ref _last);

		/// <summary>Creates a key with a new number.</summary>
		/// <param name="composite">Whether the key is a pair.</param>
		/// <returns>The key.</returns>
		public static Key New(bool composite) => new(Next(), composite);

		/// <summary>Takes the key through a data source.</summary>
		/// <param name="source">The data source.</param>
		/// <param name="shared">Whether the lock is shared.</param>
		/// <param name="transactional">Whether the lock ends with a transaction.</param>
		/// <param name="cancellationToken">Cancels the wait.</param>
		/// <returns>The lock.</returns>
		public async Task<AdvisoryLock> AcquireAsync(NpgsqlDataSource source, bool shared, bool transactional, CancellationToken cancellationToken)
			=> (transactional, shared, Composite) switch
			{
				(false, false, false) => await source.AcquireAdvisoryLockAsync(Single, cancellationToken),
				(false, false, true) => await source.AcquireAdvisoryLockAsync(RESOURCE_TYPE, Id, cancellationToken),
				(false, true, false) => await source.AcquireSharedAdvisoryLockAsync(Single, cancellationToken),
				(false, true, true) => await source.AcquireSharedAdvisoryLockAsync(RESOURCE_TYPE, Id, cancellationToken),
				(true, false, false) => await source.AcquireAdvisoryTransactionLockAsync(Single, cancellationToken),
				(true, false, true) => await source.AcquireAdvisoryTransactionLockAsync(RESOURCE_TYPE, Id, cancellationToken),
				(true, true, false) => await source.AcquireSharedAdvisoryTransactionLockAsync(Single, cancellationToken),
				(true, true, true) => await source.AcquireSharedAdvisoryTransactionLockAsync(RESOURCE_TYPE, Id, cancellationToken)
			};

		/// <summary>Tries the key through a data source.</summary>
		/// <param name="source">The data source.</param>
		/// <param name="shared">Whether the lock is shared.</param>
		/// <param name="transactional">Whether the lock ends with a transaction.</param>
		/// <param name="cancellationToken">Cancels the call.</param>
		/// <returns>The lock, or <see langword="null"/>.</returns>
		public async Task<AdvisoryLock?> TryAcquireAsync(NpgsqlDataSource source, bool shared, bool transactional, CancellationToken cancellationToken)
			=> (transactional, shared, Composite) switch
			{
				(false, false, false) => await source.TryAcquireAdvisoryLockAsync(Single, cancellationToken),
				(false, false, true) => await source.TryAcquireAdvisoryLockAsync(RESOURCE_TYPE, Id, cancellationToken),
				(false, true, false) => await source.TryAcquireSharedAdvisoryLockAsync(Single, cancellationToken),
				(false, true, true) => await source.TryAcquireSharedAdvisoryLockAsync(RESOURCE_TYPE, Id, cancellationToken),
				(true, false, false) => await source.TryAcquireAdvisoryTransactionLockAsync(Single, cancellationToken),
				(true, false, true) => await source.TryAcquireAdvisoryTransactionLockAsync(RESOURCE_TYPE, Id, cancellationToken),
				(true, true, false) => await source.TryAcquireSharedAdvisoryTransactionLockAsync(Single, cancellationToken),
				(true, true, true) => await source.TryAcquireSharedAdvisoryTransactionLockAsync(RESOURCE_TYPE, Id, cancellationToken)
			};

		/// <summary>Tries a session lock on a connection.</summary>
		/// <param name="connection">The connection.</param>
		/// <param name="shared">Whether the lock is shared.</param>
		/// <returns>Whether it was granted.</returns>
		public Task<bool> TryLockAsync(NpgsqlConnection connection, bool shared)
		{
			CancellationToken cancellationToken = TestContext.Current.CancellationToken;
			return Composite
				? shared ? connection.TryAcquireSharedAdvisoryLockAsync(RESOURCE_TYPE, Id, cancellationToken) : connection.TryAcquireAdvisoryLockAsync(RESOURCE_TYPE, Id, cancellationToken)
				: shared ? connection.TryAcquireSharedAdvisoryLockAsync(Single, cancellationToken) : connection.TryAcquireAdvisoryLockAsync(Single, cancellationToken);
		}

		/// <summary>Releases a session lock of a connection.</summary>
		/// <param name="connection">The connection.</param>
		/// <param name="shared">Whether the lock is shared.</param>
		/// <returns>Whether a lock of that mode was held.</returns>
		public Task<bool> ReleaseAsync(NpgsqlConnection connection, bool shared)
		{
			CancellationToken cancellationToken = TestContext.Current.CancellationToken;
			return Composite
				? shared ? connection.ReleaseSharedAdvisoryLockAsync(RESOURCE_TYPE, Id, cancellationToken) : connection.ReleaseAdvisoryLockAsync(RESOURCE_TYPE, Id, cancellationToken)
				: shared ? connection.ReleaseSharedAdvisoryLockAsync(Single, cancellationToken) : connection.ReleaseAdvisoryLockAsync(Single, cancellationToken);
		}

		/// <summary>Takes the key in a transaction of a lock object.</summary>
		/// <param name="holder">The lock object.</param>
		/// <param name="shared">Whether the lock is shared.</param>
		/// <param name="cancellationToken">Cancels the wait.</param>
		/// <returns>The transaction lock.</returns>
		public Task<AdvisoryTransactionLock> AcquireTransactionAsync(AdvisoryLock holder, bool shared, CancellationToken cancellationToken)
			=> Composite
				? shared ? holder.AcquireSharedAdvisoryTransactionLockAsync(RESOURCE_TYPE, Id, cancellationToken) : holder.AcquireAdvisoryTransactionLockAsync(RESOURCE_TYPE, Id, cancellationToken)
				: shared ? holder.AcquireSharedAdvisoryTransactionLockAsync(Single, cancellationToken) : holder.AcquireAdvisoryTransactionLockAsync(Single, cancellationToken);

		/// <summary>Tries the key in a transaction of a lock object.</summary>
		/// <param name="holder">The lock object.</param>
		/// <param name="shared">Whether the lock is shared.</param>
		/// <param name="cancellationToken">Cancels the call.</param>
		/// <returns>The transaction lock and whether the key was granted.</returns>
		public Task<(AdvisoryTransactionLock? Lock, bool Acquired)> TryAcquireTransactionAsync(AdvisoryLock holder, bool shared, CancellationToken cancellationToken)
			=> Composite
				? shared ? holder.TryAcquireSharedAdvisoryTransactionLockAsync(RESOURCE_TYPE, Id, cancellationToken) : holder.TryAcquireAdvisoryTransactionLockAsync(RESOURCE_TYPE, Id, cancellationToken)
				: shared ? holder.TryAcquireSharedAdvisoryTransactionLockAsync(Single, cancellationToken) : holder.TryAcquireAdvisoryTransactionLockAsync(Single, cancellationToken);
	}
}
