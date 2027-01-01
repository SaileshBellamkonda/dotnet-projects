// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Npgsql;

namespace GoldBull.LogMgmt.Samples.Database;

/// <summary>The database a sample starts, and what it asks of one it is given.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SampleDatabaseContainerTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task WithoutASetting_AContainerHasTheSchemas_AndAGivenDatabaseIsOnlyChecked()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(Token);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		await using SampleDatabase container = await SampleDatabase.OpenAsync(connectionString: null, [SampleSchema.Core], Token);

		Assert.True(container.IsContainer);

		// The logging schema was not asked for, so it is not there, and the sample applies nothing to a given database.
		SampleStartupException exception = await Assert.ThrowsAsync<SampleStartupException>(
			() => SampleDatabase.OpenAsync(container.ConnectionString, [SampleSchema.Core, SampleSchema.Logging], Token));

		Assert.Contains("logging", exception.Message, StringComparison.Ordinal);
		Assert.Equal(0L, await ScalarAsync(container.ConnectionString, "SELECT count(*) FROM pg_namespace WHERE nspname = 'logging'"));

		await using SampleDatabase full = await SampleDatabase.OpenAsync(connectionString: null, [SampleSchema.Core, SampleSchema.Logging], Token);
		await using SampleDatabase given = await SampleDatabase.OpenAsync(full.ConnectionString, [SampleSchema.Core, SampleSchema.Logging], Token);
		Assert.False(given.IsContainer);
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The test's own literal text.")]
	private static async Task<object?> ScalarAsync(string connectionString, string sql)
	{
		await using NpgsqlConnection connection = new(connectionString);
		await connection.OpenAsync(Token);

		await using NpgsqlCommand command = new(sql, connection);
		return await command.ExecuteScalarAsync(Token);
	}
}
