// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Npgsql;

namespace GoldBull.OpsRotaPlus.Samples.Database;

/// <summary>The database a sample starts, and what it asks of one it is given.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SampleDatabaseContainerTests
{
	[Fact]
	public async Task WithoutASetting_AContainerHasTheSchemasAskedFor_AndAGivenDatabaseIsOnlyChecked()
	{
		await SkipWithoutAnEngineAsync();

		await using SampleDatabase container = await SampleDatabase.OpenAsync(
			connectionString: null, [SampleSchema.Core, SampleSchema.OpsRotaPlus], TestContext.Current.CancellationToken);

		Assert.True(container.IsContainer);

		await using SampleDatabase given = await SampleDatabase.OpenAsync(
			container.ConnectionString, [SampleSchema.Core, SampleSchema.OpsRotaPlus], TestContext.Current.CancellationToken);
		Assert.False(given.IsContainer);

		// The workflow schema was not asked for, so it is not there, and the sample applies nothing to a given database.
		SampleStartupException exception = await Assert.ThrowsAsync<SampleStartupException>(
			() => SampleDatabase.OpenAsync(container.ConnectionString, [SampleSchema.Core, SampleSchema.Workflow], TestContext.Current.CancellationToken));

		Assert.Contains("workflow", exception.Message, StringComparison.Ordinal);
		Assert.Equal(0L, await ScalarAsync(container.ConnectionString, "SELECT count(*) FROM pg_namespace WHERE nspname = 'workflow'"));
	}

	private static async Task SkipWithoutAnEngineAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(TestContext.Current.CancellationToken);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The test's own literal text.")]
	private static async Task<object?> ScalarAsync(string connectionString, string sql)
	{
		await using NpgsqlConnection connection = new(connectionString);
		await connection.OpenAsync(TestContext.Current.CancellationToken);

		await using NpgsqlCommand command = new(sql, connection);
		return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
	}
}
