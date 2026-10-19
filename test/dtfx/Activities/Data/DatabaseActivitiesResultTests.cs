// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// Tests of what the database activities return and throw, observed over a capturing provider.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseActivitiesResultTests
{
	/// <summary>
	/// Verifies that a non-query command reports the affected row count, and that the command text, command type and connection string reach the provider.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteNonQueryV2Async_WhenTheCommandRuns_ReturnsTheAffectedRowCount()
	{
		// Arrange
		using DatabaseTestHost host = new();
		host.Factory.RowsAffected = 7;

		// Act
		ActivityResponse<int> response = await host.Activities.ExecuteNonQueryV2Async("sp_archive", commandType: CommandType.StoredProcedure);

		// Assert
		Assert.Equal(ActivityCode.Success, response.Code);
		Assert.Equal(7, response.Data);
		CapturingDbCommand command = host.Command;
		Assert.Equal("sp_archive", command.CommandText);
		Assert.Equal(CommandType.StoredProcedure, command.CommandType);
		Assert.Equal("Fake", Assert.IsType<CapturingDbConnection>(command.Connection).ConnectionString);
	}

	/// <summary>
	/// Verifies that a query returns one object per row, keyed by column name, with nulls kept as JSON nulls.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteQueryV2Async_WithRows_ReturnsOneObjectPerRowKeyedByColumnName()
	{
		// Arrange
		using DatabaseTestHost host = new();
		host.Factory.ResultColumns = ["id", "name", "note"];
		host.Factory.ResultRows = [[1L, "alpha", DBNull.Value], [2L, "beta", "second"]];

		// Act
		ActivityResponse<JArray> response = await host.Activities.ExecuteQueryV2Async("SELECT id, name, note FROM t");

		// Assert
		Assert.Equal(ActivityCode.Success, response.Code);
		JArray rows = Assert.IsType<JArray>(response.Data);
		Assert.Equal(2, rows.Count);
		JObject first = Assert.IsType<JObject>(rows[0]);
		Assert.Equal(1L, first.Value<long>("id"));
		Assert.Equal("alpha", first.Value<string>("name"));
		Assert.Equal(JTokenType.Null, first["note"]!.Type);
		JObject second = Assert.IsType<JObject>(rows[1]);
		Assert.Equal("second", second.Value<string>("note"));
	}

	/// <summary>
	/// Verifies that a query with no rows returns an empty array and not <see langword="null"/>.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteQueryV2Async_WithNoRows_ReturnsAnEmptyArray()
	{
		// Arrange
		using DatabaseTestHost host = new();
		host.Factory.ResultColumns = ["id"];

		// Act
		ActivityResponse<JArray> response = await host.Activities.ExecuteQueryV2Async("SELECT id FROM t WHERE 1 = 0");

		// Assert
		Assert.Equal(ActivityCode.Success, response.Code);
		Assert.Empty(Assert.IsType<JArray>(response.Data));
	}

	/// <summary>
	/// Verifies that a scalar command returns its value as a JSON token.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteScalarV2Async_WithAValue_ReturnsItAsAToken()
	{
		// Arrange
		using DatabaseTestHost host = new();
		host.Factory.ScalarResult = 42L;

		// Act
		ActivityResponse<JToken> response = await host.Activities.ExecuteScalarV2Async("SELECT count(*) FROM t");

		// Assert
		Assert.Equal(ActivityCode.Success, response.Code);
		Assert.Equal(42L, Assert.IsType<JValue>(response.Data).Value);
	}

	/// <summary>
	/// Verifies that a scalar command without a result returns a successful response whose data is <see langword="null"/>.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteScalarV2Async_WithNoResult_ReturnsSuccessWithoutData()
	{
		// Arrange
		using DatabaseTestHost host = new();
		host.Factory.ScalarResult = null;

		// Act
		ActivityResponse<JToken> response = await host.Activities.ExecuteScalarV2Async("SELECT max(id) FROM t WHERE 1 = 0");

		// Assert
		Assert.Equal(ActivityCode.Success, response.Code);
		Assert.Null(response.Data);
	}

	/// <summary>
	/// Verifies that a provider that is not registered fails the activity with a durable task failure that names the provider.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteNonQueryV2Async_WithAnUnregisteredProvider_ThrowsADurableTaskFailure()
	{
		// Arrange
		using DatabaseTestHost host = new(options => options.ProviderName = "not-registered-provider");

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(
			() => host.Activities.ExecuteNonQueryV2Async("DELETE FROM t"));

		// Assert
		Assert.Contains("not-registered-provider", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an error raised by the provider while a command runs is rethrown as a durable task failure that keeps the original as its inner exception.
	/// </summary>
	/// <param name="activity">The activity to run: <c>NonQuery</c>, <c>Query</c> or <c>Scalar</c>.</param>
	/// <returns>A task that completes when the test has finished.</returns>
	[Theory]
	[InlineData("NonQuery")]
	[InlineData("Query")]
	[InlineData("Scalar")]
	public async Task Execute_WhenTheProviderFails_ThrowsADurableTaskFailureWithTheOriginalAsInnerException(string activity)
	{
		// Arrange
		using DatabaseTestHost host = new();
		InvalidOperationException original = new("the connection was reset");
		host.Factory.ExecuteFailure = original;

		// Act
		Func<Task> run = activity switch
		{
			"NonQuery" => () => host.Activities.ExecuteNonQueryV2Async("DELETE FROM t"),
			"Query" => () => host.Activities.ExecuteQueryV2Async("SELECT 1"),
			_ => () => host.Activities.ExecuteScalarV2Async("SELECT 1"),
		};
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(run);

		// Assert
		Assert.Same(original, failure.InnerException);
		Assert.Equal(original.Message, failure.Message);
	}
}
