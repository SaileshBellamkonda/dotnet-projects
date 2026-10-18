// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Data.Internal;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// Proves <see cref="DatabaseSteps"/> threads its <see cref="CancellationToken"/> parameter through to the
/// underlying ADO.NET calls and applies <see cref="DatabaseOptions.CommandTimeout"/>, against a real
/// <see cref="Microsoft.Data.Sqlite"/> in-memory database rather than a hand-rolled ADO.NET fake.
/// </summary>
public sealed class DatabaseStepsCancellationTests
{
	static DatabaseStepsCancellationTests()
		=> DbProviderFactories.RegisterFactory("Microsoft.Data.Sqlite", SqliteFactory.Instance);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExecuteScalarV2Async_WithNoCancellation_ReturnsTheScalarResult()
	{
		DatabaseSteps steps = CreateSteps(new DatabaseOptions());

		StepResponse<JsonNode> response = await steps.ExecuteScalarV2Async("SELECT 42", cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(StepCode.Success, response.Code);
		Assert.Equal(42L, response.Data!.GetValue<long>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExecuteScalarV2Async_WithAnAlreadyCanceledToken_ThrowsOperationCanceledNotStepFailure()
	{
		DatabaseSteps steps = CreateSteps(new DatabaseOptions());
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => steps.ExecuteScalarV2Async("SELECT 42", cancellationToken: canceled.Token));

		Assert.IsNotType<StepFailureException>(thrown);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExecuteNonQueryV2Async_WithAnAlreadyCanceledToken_ThrowsOperationCanceledNotStepFailure()
	{
		DatabaseSteps steps = CreateSteps(new DatabaseOptions());
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => steps.ExecuteNonQueryV2Async("CREATE TABLE T (Id INTEGER)", cancellationToken: canceled.Token));

		Assert.IsNotType<StepFailureException>(thrown);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExecuteQueryV2Async_WithAnAlreadyCanceledToken_ThrowsOperationCanceledNotStepFailure()
	{
		DatabaseSteps steps = CreateSteps(new DatabaseOptions());
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => steps.ExecuteQueryV2Async("SELECT 42", cancellationToken: canceled.Token));

		Assert.IsNotType<StepFailureException>(thrown);
	}

	/// <summary>
	/// <see cref="DatabaseOptions.CommandTimeout"/> is applied before <see cref="DatabaseOptions.ConfigureDbCommand"/>
	/// runs, so that delegate can observe (or override) it -- exactly what this test uses to verify the value reached
	/// the real <see cref="DbCommand"/>.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExecuteScalarV2Async_WithACommandTimeout_AppliesItToTheCommandBeforeExecuting()
	{
		int? observedTimeout = null;
		DatabaseOptions options = new()
		{
			CommandTimeout = TimeSpan.FromSeconds(17),
			ConfigureDbCommand = command => observedTimeout = command.CommandTimeout,
		};
		DatabaseSteps steps = CreateSteps(options);

		await steps.ExecuteScalarV2Async("SELECT 1", cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(17, observedTimeout);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExecuteScalarV2Async_WithNoCommandTimeoutConfigured_LeavesTheProvidersOwnDefault()
	{
		int? observedTimeout = null;
		DatabaseOptions options = new() { ConfigureDbCommand = command => observedTimeout = command.CommandTimeout };
		DatabaseSteps steps = CreateSteps(options);
		using SqliteCommand defaultCommand = new();

		await steps.ExecuteScalarV2Async("SELECT 1", cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(defaultCommand.CommandTimeout, observedTimeout);
	}

	private static DatabaseSteps CreateSteps(DatabaseOptions options)
	{
		options.ProviderName = "Microsoft.Data.Sqlite";
		options.ConnectionString = "Data Source=:memory:";
		return new DatabaseSteps(options, NullLogger<DatabaseSteps>.Instance, meterFactory: null);
	}
}
