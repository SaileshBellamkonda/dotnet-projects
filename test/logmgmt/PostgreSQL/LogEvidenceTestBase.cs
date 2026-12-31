// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.LogMgmt.Evidence;

/// <summary>A database of one test with 2020 months, a fixed clock and a signing key.</summary>
/// <param name="fixture">The shared container fixture.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Base class of public xUnit test classes.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is built from literals of a test.")]
public abstract class LogEvidenceTestBase(LogMgmtPostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private protected const string CHAIN = "SELECT COALESCE(string_agg(sequence || ':' || kind, ',' ORDER BY sequence), '') FROM logging.checkpoints";

	private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP384);

	private protected ScratchDatabase Database { get; private set; } = null!;

	private protected MovingTime Clock { get; } = new(new DateTimeOffset(2020, 4, 15, 12, 7, 0, TimeSpan.Zero));

	private protected EcdsaLogCheckpointSigner Signer => new(_key);

	private protected string PublicKey => _key.ExportSubjectPublicKeyInfoPem();

	private protected static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		Database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Token).ConfigureAwait(true);
		await SchemaScripts.InstallLoggingAsync(Database.DataSource, cancellationToken: Token).ConfigureAwait(true);
		await RunAsync(
			"CREATE TABLE logging.logs_2020_01 PARTITION OF logging.logs FOR VALUES FROM ('2020-01-01+00') TO ('2020-02-01+00');"
			+ "CREATE TABLE logging.logs_2020_02 PARTITION OF logging.logs FOR VALUES FROM ('2020-02-01+00') TO ('2020-03-01+00');"
			+ "CREATE TABLE logging.logs_2020_03 PARTITION OF logging.logs FOR VALUES FROM ('2020-03-01+00') TO ('2020-04-01+00')").ConfigureAwait(true);
		NpgsqlConnection connection = await Database.DataSource.OpenConnectionAsync(Token).ConfigureAwait(true);
		await using (connection.ConfigureAwait(true))
		{
			await connection.ReloadTypesAsync(Token).ConfigureAwait(true);
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await Database.DisposeAsync().ConfigureAwait(true);
		_key.Dispose();
		GC.SuppressFinalize(this);
	}

	// An entry of a month of 2020 that arrived at a time.
	private protected Task InsertAsync(string month, string arrived, string message = "m")
		=> RunAsync(
			"INSERT INTO logging.logs (application_id, timestamp, level, message, properties, created_at) "
			+ $"VALUES ('11111111-2222-3333-4444-555555555555', '2020-{month}-15+00', 'Information', '{message}', 'k=>v', '{arrived}')");

	// What the owner can do and the triggers otherwise refuse.
	private protected Task TamperAsync(string statement)
		=> RunAsync($"SET session_replication_role = replica; {statement}; SET session_replication_role = origin");

	private protected LogCheckpointService Service(ILogCheckpointPublisher? publisher = null, ILogCheckpointSigner? signer = null)
		=> new(Database.DataSource, signer ?? Signer, publisher, new LogCheckpointOptions(), Clock, NullLogger<LogCheckpointService>.Instance);

	private protected async Task<int> SealAsync(ILogCheckpointPublisher? publisher = null)
	{
		using LogCheckpointService service = Service(publisher);

		return await service.RunOnceAsync(Token).ConfigureAwait(true);
	}

	private protected async Task<LogVerificationReport> VerifyAsync(IReadOnlyList<LogCheckpoint>? published = null, params string[] keys)
		=> await new LogCheckpointVerifier(Database.DataSource)
			.VerifyAsync(keys.Length == 0 ? [PublicKey] : keys, published, Token).ConfigureAwait(true);

	private protected async Task<List<LogCheckpoint>> ChainAsync()
	{
		NpgsqlConnection connection = await Database.DataSource.OpenConnectionAsync(Token).ConfigureAwait(true);
		await using (connection.ConfigureAwait(true))
		{
			return await LogCheckpointDatabase.ReadAsync(connection, cancellationToken: Token).ConfigureAwait(true);
		}
	}

	private protected async Task RunAsync(string sql) => await SchemaScripts.RunAsync(Database.DataSource, sql, Token).ConfigureAwait(true);

	private protected async Task<object?> ScalarAsync(string sql)
	{
		NpgsqlCommand command = Database.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(true))
		{
			return await command.ExecuteScalarAsync(Token).ConfigureAwait(true);
		}
	}

	private protected sealed class MovingTime(DateTimeOffset now) : TimeProvider
	{
		public DateTimeOffset Now { get; set; } = now;

		public override DateTimeOffset GetUtcNow() => Now;
	}

	private protected sealed class MemoryPublisher : ILogCheckpointPublisher
	{
		public List<LogCheckpoint> Published { get; } = [];

		public bool Fails { get; set; }

		public Task PublishAsync(LogCheckpoint checkpoint, CancellationToken cancellationToken = default)
		{
			if (Fails)
			{
				throw new IOException("unreachable");
			}

			Published.Add(checkpoint);
			return Task.CompletedTask;
		}

		public Task<IReadOnlyList<LogCheckpoint>> ReadAsync(CancellationToken cancellationToken = default)
			=> Task.FromResult<IReadOnlyList<LogCheckpoint>>([.. Published]);
	}
}
