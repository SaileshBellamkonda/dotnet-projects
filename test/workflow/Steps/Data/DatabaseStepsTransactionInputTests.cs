// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Data.Internal;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>What the <c>Database/Transaction</c> step refuses before it reaches a database, which needs no server.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseStepsTransactionInputTests
{
	static DatabaseStepsTransactionInputTests()
		=> DbProviderFactories.RegisterFactory("Npgsql", NpgsqlFactory.Instance);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// The connection string cannot be used, so reaching the connection would fail with another message.
	[Fact]
	public async Task Transaction_WithoutAStatement_FailsBeforeItConnects()
	{
		DatabaseSteps steps = CreateSteps("not a connection string", new RecordingLogger());

		StepFailureException empty = await Assert.ThrowsAsync<StepFailureException>(
			() => steps.ExecuteTransactionV1Async([], cancellationToken: Token)).ConfigureAwait(true);
		StepFailureException missing = await Assert.ThrowsAsync<StepFailureException>(
			() => steps.ExecuteTransactionV1Async(null!, cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal("Database/Transaction needs at least one statement.", empty.Message);
		Assert.Equal(empty.Message, missing.Message);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	public async Task Transaction_WithAStatementWithoutACommand_FailsBeforeItConnects(string? command)
	{
		DatabaseSteps steps = CreateSteps("not a connection string", new RecordingLogger());

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => steps.ExecuteTransactionV1Async([new("SELECT 1"), new(command!)], cancellationToken: Token)).ConfigureAwait(true);
		StepFailureException missing = await Assert.ThrowsAsync<StepFailureException>(
			() => steps.ExecuteTransactionV1Async([new("SELECT 1"), null!], cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal("Statement 2 of 2 has no command.", thrown.Message);
		Assert.Equal(thrown.Message, missing.Message);
	}

	// An unquoted semicolon in a password makes its rest a keyword, which Npgsql quotes in its error message.
	[Fact]
	public async Task Transaction_WithAConnectionStringTheProviderRefuses_FailsWithoutItsText()
	{
		RecordingLogger logger = new();
		DatabaseSteps steps = CreateSteps("Host=127.0.0.1;Password=first-9c1d;second-4b7e=1", logger);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => steps.ExecuteTransactionV1Async([new("SELECT 1")], cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal("The database connection could not be opened (ArgumentException).", thrown.Message);
		Assert.Null(thrown.InnerException);
		string entry = Assert.Single(logger.Entries);
		foreach (string text in new[] { thrown.ToString(), entry })
		{
			Assert.DoesNotContain("9c1d", text, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("4b7e", text, StringComparison.OrdinalIgnoreCase);
		}
	}

	[Fact]
	public async Task Transaction_WithAnAlreadyCanceledToken_ThrowsOperationCanceledNotStepFailure()
	{
		DatabaseSteps steps = CreateSteps("Host=127.0.0.1;Port=1;Username=u;Password=p", new RecordingLogger());
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync().ConfigureAwait(true);

		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => steps.ExecuteTransactionV1Async([new("SELECT 1")], cancellationToken: canceled.Token)).ConfigureAwait(true);

		Assert.IsNotType<StepFailureException>(thrown);
	}

	private static DatabaseSteps CreateSteps(string connectionString, RecordingLogger logger)
		=> new(new DatabaseOptions { ProviderName = "Npgsql", ConnectionString = connectionString }, logger, meterFactory: null);
}
