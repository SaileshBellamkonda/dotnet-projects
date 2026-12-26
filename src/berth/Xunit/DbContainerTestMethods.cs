// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Xunit;

internal sealed class DbContainerTestMethods(DbProviderFactory dbProviderFactory, Lazy<string> connectionString) : IDbContainerTestMethods, IAsyncDisposable
{
	private readonly DbProviderFactory _dbProviderFactory = dbProviderFactory ?? throw new ArgumentNullException(nameof(dbProviderFactory));
	private readonly Lazy<string> _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

	private DbDataSource? _dbDataSource;
	private DbDataSource DbDataSource
	{
		get
		{
			_dbDataSource ??= _dbProviderFactory.CreateDataSource(_connectionString.Value);
			return _dbDataSource;
		}
	}

	public DbConnection CreateConnection() => DbDataSource.CreateConnection();

	public DbConnection OpenConnection() => DbDataSource.OpenConnection();

	public ValueTask<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken = default) => DbDataSource.OpenConnectionAsync(cancellationToken);

	public DbCommand CreateCommand(string? commandText = null) => DbDataSource.CreateCommand(commandText);

	public DbBatch CreateBatch() => DbDataSource.CreateBatch();

	public ValueTask DisposeAsync() => _dbDataSource?.DisposeAsync() ?? ValueTask.CompletedTask;
}
