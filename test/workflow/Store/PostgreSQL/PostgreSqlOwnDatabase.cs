// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// A database of its own with every script applied, for tests whose rows would change what the planner does with the
/// database that the other test classes share, or whose expectation about a plan depends on the rows there are.
/// </summary>
/// <param name="container">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Test fixture consumed via xUnit's IClassFixture, which requires a public type.")]
public sealed class PostgreSqlOwnDatabase(PostgreSqlContainerFixture container) : IAsyncDisposable
{
	private static readonly string[] _schemas = ["core", "workflow"];

	private ScratchDatabase? _database;

	/// <summary>Gets the database, which the first call creates.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the data source of the database.</returns>
	/// <remarks>Created on first use rather than in a fixture hook, so that a machine without an engine skips the test.</remarks>
	public async Task<NpgsqlDataSource> GetDataSourceAsync(CancellationToken cancellationToken = default)
	{
		if (_database is null)
		{
			ScratchDatabase database = await ScratchDatabase.CreateAsync(container.ConnectionString, cancellationToken).ConfigureAwait(false);
			foreach (string schema in _schemas)
			{
				foreach ((_, string path) in SchemaScripts.List(schema))
				{
					await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
				}
			}

			await SqlStatements.ExecuteAsync(database.DataSource, "CALL workflow.sp_ensure_partitions()", cancellationToken).ConfigureAwait(false);
			_database = database;
		}

		return _database.DataSource;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_database is not null)
		{
			await _database.DisposeAsync().ConfigureAwait(false);
		}
	}
}
