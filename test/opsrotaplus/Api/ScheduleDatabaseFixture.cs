// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// A PostgreSQL container with the <c>core</c> and <c>opsrotaplus</c> schemas. Without a Docker engine nothing is
/// started and the test that asks for the database skips.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit constructs class fixtures.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is this repository's own schema scripts, never user input.")]
public sealed class ScheduleDatabaseFixture : IAsyncLifetime
{
	private PostgreSqlContainer? _container;

	private ServiceProvider? _provider;

	private string? _skipReason;

	/// <summary>Gets the stores over the container database, or skips the calling test without a Docker engine.</summary>
	/// <value>The services; the fixture owns them.</value>
	public IServiceProvider Services
	{
		get
		{
			if (_skipReason is not null)
			{
				Assert.Skip(_skipReason);
			}

			return _provider ?? throw new InvalidOperationException("The fixture has not been initialized.");
		}
	}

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

		NpgsqlDataSourceBuilder builder = new(_container.GetConnectionString());

		// The data operations read JSON columns as nodes.
		builder.EnableDynamicJson();
		NpgsqlDataSource dataSource = builder.Build();

		foreach (string schema in (string[])["core", "opsrotaplus"])
		{
			foreach (string path in Scripts(schema))
			{
				NpgsqlCommand command = dataSource.CreateCommand(await File.ReadAllTextAsync(path).ConfigureAwait(false));
				await using (command.ConfigureAwait(false))
				{
					await command.ExecuteNonQueryAsync().ConfigureAwait(false);
				}
			}
		}

		ServiceCollection services = [];
		services.AddSingleton(_ => dataSource);
		services.AddLogging();
		services.AddOpsRotaPlusPostgreSQL();
		_provider = services.BuildServiceProvider();
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		// The container registers the data source by factory, so disposing the provider disposes it too.
		if (_provider is not null)
		{
			await _provider.DisposeAsync().ConfigureAwait(false);
		}

		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}

	// In the order of their numbers, which is the order they apply in.
	private static IEnumerable<string> Scripts(string schema)
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, "dotnet-projects.slnx")))
			{
				return Directory.GetFiles(Path.Combine(directory.FullName, "database", "postgresql", schema), "*.pgsql")
					.OrderBy(static path => int.Parse(Path.GetFileName(path).Split('-')[0], CultureInfo.InvariantCulture));
			}
		}

		throw new InvalidOperationException("The repository root was not found above the test output.");
	}
}
