// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Data.Internal;

using Microsoft.Data.Sqlite;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// What <c>Database/Query</c>, <c>Database/NonQuery</c> and <c>Database/Scalar</c> keep of a failure: nothing of the provider's text when the connection
/// cannot be opened, and all of it when a statement fails.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseStepsFailureTests
{
	static DatabaseStepsFailureTests()
	{
		DbProviderFactories.RegisterFactory("Npgsql", NpgsqlFactory.Instance);
		DbProviderFactories.RegisterFactory("Microsoft.Data.Sqlite", SqliteFactory.Instance);
	}

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// An unquoted semicolon in a password makes its rest a keyword, which Npgsql quotes in its error message.
	[Theory]
	[InlineData("Query")]
	[InlineData("NonQuery")]
	[InlineData("Scalar")]
	public async Task AStep_WithAConnectionStringTheProviderRefuses_FailsWithoutItsText(string step)
	{
		RecordingLogger logger = new();
		DatabaseSteps steps = CreateSteps("Npgsql", "Host=127.0.0.1;Password=first-9c1d;second-4b7e=1", logger);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(steps, step, "SELECT 1")).ConfigureAwait(true);

		Assert.Equal("The database connection could not be opened (ArgumentException).", thrown.Message);
		Assert.Null(thrown.InnerException);
		string entry = Assert.Single(logger.Entries);
		foreach (string text in new[] { thrown.ToString(), entry })
		{
			Assert.DoesNotContain("9c1d", text, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("4b7e", text, StringComparison.OrdinalIgnoreCase);
		}
	}

	[Theory]
	[InlineData("Query")]
	[InlineData("NonQuery")]
	[InlineData("Scalar")]
	public async Task AStep_WhoseStatementFails_KeepsTheMessageOfTheProvider(string step)
	{
		RecordingLogger logger = new();
		DatabaseSteps steps = CreateSteps("Microsoft.Data.Sqlite", "Data Source=:memory:", logger);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(steps, step, "SELECT * FROM missing_table"))
			.ConfigureAwait(true);

		Assert.Contains("missing_table", thrown.Message, StringComparison.Ordinal);
		Assert.IsType<SqliteException>(thrown.InnerException);
		Assert.Contains("missing_table", Assert.Single(logger.Entries), StringComparison.Ordinal);
	}

	private static Task RunAsync(DatabaseSteps steps, string step, string command) => step switch
	{
		"Query" => steps.ExecuteQueryV2Async(command, cancellationToken: Token),
		"NonQuery" => steps.ExecuteNonQueryV2Async(command, cancellationToken: Token),
		_ => steps.ExecuteScalarV2Async(command, cancellationToken: Token),
	};

	private static DatabaseSteps CreateSteps(string providerName, string connectionString, RecordingLogger logger)
		=> new(new DatabaseOptions { ProviderName = providerName, ConnectionString = connectionString }, logger, meterFactory: null);
}
