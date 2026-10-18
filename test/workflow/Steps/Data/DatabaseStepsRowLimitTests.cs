// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Data.Internal;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// Proves <see cref="DatabaseOptions.MaxRows"/> bounds the result of a query: a larger result fails the step instead of
/// being cut short.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseStepsRowLimitTests
{
	private const string THREE_ROWS = "SELECT 'secret-1' AS Value UNION ALL SELECT 'secret-2' UNION ALL SELECT 'secret-3'";

	static DatabaseStepsRowLimitTests()
		=> DbProviderFactories.RegisterFactory("Microsoft.Data.Sqlite", SqliteFactory.Instance);

	/// <summary>Verifies that a result with more rows than the limit fails with the limit and none of the data.</summary>
	[Fact]
	public async Task ExecuteQuery_WithMoreRowsThanTheLimit_Fails()
	{
		DatabaseSteps steps = CreateSteps(maxRows: 2);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => steps.ExecuteQueryV2Async(THREE_ROWS, cancellationToken: TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal("The query returned more rows than DatabaseOptions.MaxRows (2).", thrown.Message);
	}

	/// <summary>Verifies that a result at the limit, or under no limit, is returned whole.</summary>
	/// <param name="maxRows">The configured limit.</param>
	[Theory]
	[InlineData(3)]
	[InlineData(null)]
	public async Task ExecuteQuery_WithinTheLimit_ReturnsEveryRow(int? maxRows)
	{
		DatabaseSteps steps = CreateSteps(maxRows);

		StepResponse<JsonArray> response = await steps.ExecuteQueryV2Async(THREE_ROWS, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(3, response.Data!.Count);
	}

	/// <summary>Verifies that a limit that admits no row is refused when the steps are created.</summary>
	/// <param name="maxRows">The configured limit.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void Constructor_WithALimitBelowOne_Throws(int maxRows)
	{
		ArgumentOutOfRangeException thrown = Assert.Throws<ArgumentOutOfRangeException>(() => CreateSteps(maxRows));

		Assert.Equal("databaseOptions", thrown.ParamName);
		Assert.StartsWith("DatabaseOptions.MaxRows must be at least 1, or null for no limit.", thrown.Message, StringComparison.Ordinal);
	}

	private static DatabaseSteps CreateSteps(int? maxRows)
		=> new(
			new DatabaseOptions { ProviderName = "Microsoft.Data.Sqlite", ConnectionString = "Data Source=:memory:", MaxRows = maxRows },
			NullLogger<DatabaseSteps>.Instance,
			meterFactory: null);
}
