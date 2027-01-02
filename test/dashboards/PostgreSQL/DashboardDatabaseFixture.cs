// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>Starts one PostgreSQL container with the <c>core</c> and <c>dashboards</c> scripts applied to its database.</summary>
/// <remarks>Without a Docker engine nothing starts and every test skips; with one, a failure to start fails the tests.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Fixed text and this repository's scripts; nothing is user input.")]
public sealed class DashboardDatabaseFixture : IAsyncLifetime
{
	private PostgreSqlContainer? _container;
	private NpgsqlDataSource? _dataSource;
	private string? _skipReason;

	/// <summary>Gets the data source of the deployed database, or skips the calling test when no Docker engine answers.</summary>
	public NpgsqlDataSource DataSource
	{
		get
		{
			if (_skipReason is not null)
			{
				Assert.Skip(_skipReason);
			}

			return _dataSource ?? throw new InvalidOperationException("The fixture has not been initialized.");
		}
	}

	/// <summary>Gets the connection string of the database, or skips the calling test when no Docker engine answers.</summary>
	public string ConnectionString => _container is null ? DataSource.ConnectionString : _container.GetConnectionString();

	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync().ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		_container = new PostgreSqlBuilder("postgres:16-alpine").Build();
		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(5));
		await _container.StartAsync(limit.Token).ConfigureAwait(false);
		_dataSource = NpgsqlDataSource.Create(_container.GetConnectionString());
		await SchemaScripts.RunAsync(_dataSource, "core", "dashboards").ConfigureAwait(false);
	}

	/// <summary>Creates an empty database on the same server.</summary>
	public async Task<NpgsqlDataSource> CreateEmptyDatabaseAsync()
	{
		string name = "scratch_" + Guid.NewGuid().ToString("N");
		await SchemaScripts.ExecuteAsync(DataSource, $"CREATE DATABASE {name}").ConfigureAwait(false);

		return NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(ConnectionString) { Database = name }.ConnectionString);
	}

	public async ValueTask DisposeAsync()
	{
		if (_dataSource is not null)
		{
			await _dataSource.DisposeAsync().ConfigureAwait(false);
		}

		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}
}
