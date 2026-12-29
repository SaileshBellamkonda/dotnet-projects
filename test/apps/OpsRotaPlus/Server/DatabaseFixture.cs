// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Npgsql;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>
/// One PostgreSQL 16 container for the tests of this collection, with the scripts of the service applied to a template
/// database that each test copies, so that no test sees the alerts or runs of another. The tests skip where no Docker
/// engine answers.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Consumed via xUnit's ICollectionFixture, which requires a public type.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is this repository's schema scripts and database names made of a Guid.")]
public sealed class DatabaseFixture : IAsyncLifetime
{
	private const string TEMPLATE = "service_template";

	private PostgreSqlContainer? _container;

	private string? _skipReason;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(CancellationToken.None).ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		_container = new PostgreSqlBuilder("postgres:16-alpine").Build();
		await _container.StartAsync().ConfigureAwait(false);
		await ExecuteAsync(_container.GetConnectionString(), $"CREATE DATABASE {TEMPLATE}").ConfigureAwait(false);

		string repository = FindRepositoryRoot();
		foreach (string schema in (string[])["core", "opsrotaplus", "workflow"])
		{
			string folder = Path.Combine(repository, "database", "postgresql", schema);
			foreach (string script in Directory.GetFiles(folder, "*.pgsql").Order(StringComparer.Ordinal))
			{
				await ExecuteAsync(ConnectionString(TEMPLATE), await File.ReadAllTextAsync(script).ConfigureAwait(false)).ConfigureAwait(false);
			}
		}
	}

	/// <summary>Creates a database with the schemas and nothing else, and returns its connection string.</summary>
	public async Task<string> CreateDatabaseAsync()
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		string name = $"service_{Guid.NewGuid():N}";
		await ExecuteAsync(_container!.GetConnectionString(), $"CREATE DATABASE {name} TEMPLATE {TEMPLATE}").ConfigureAwait(false);
		return ConnectionString(name);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}

	// No pool: a pooled connection would keep the template in use, which refuses the copy.
	private string ConnectionString(string database) =>
		new NpgsqlConnectionStringBuilder(_container!.GetConnectionString()) { Database = database, Pooling = database != TEMPLATE }.ConnectionString;

	private static async Task ExecuteAsync(string connectionString, string sql)
	{
		NpgsqlConnection connection = new(connectionString);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync().ConfigureAwait(false);
			NpgsqlCommand command = new(sql, connection);
			await using (command.ConfigureAwait(false))
			{
				await command.ExecuteNonQueryAsync().ConfigureAwait(false);
			}
		}
	}

	private static string FindRepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, "dotnet-projects.slnx")))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException("The repository root was not found above the test output.");
	}
}

/// <summary>The tests that share the container.</summary>
[CollectionDefinition(Name)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit collection definitions must be public.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The xUnit name of a collection definition.")]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
	/// <summary>The name of the collection.</summary>
	public const string Name = "Database";
}
