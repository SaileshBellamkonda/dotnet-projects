// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Data.Internal;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// Tests of <see cref="DatabaseOptions.MaxRows"/>, the bound on the rows the query activity returns.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseActivitiesRowLimitTests
{
	/// <summary>
	/// Verifies that a result with more rows than the limit fails with a message that names the option and the limit, and none of the data.
	/// </summary>
	[Fact]
	public async Task ExecuteQuery_WithMoreRowsThanTheLimit_Fails()
	{
		// Arrange
		using DatabaseTestHost host = new(static options => options.MaxRows = 2);
		ReturnRows(host, 3);

		// Act
		DurableTaskFailureException exception = await Assert.ThrowsAsync<DurableTaskFailureException>(() => host.Activities.ExecuteQueryV2Async("SELECT name FROM t"));

		// Assert
		Assert.Equal("The query returned more rows than DatabaseOptions.MaxRows (2).", exception.Message);
	}

	/// <summary>
	/// Verifies that a result with exactly as many rows as the limit is returned whole.
	/// </summary>
	[Fact]
	public async Task ExecuteQuery_WithAsManyRowsAsTheLimit_ReturnsThem()
	{
		// Arrange
		using DatabaseTestHost host = new(static options => options.MaxRows = 2);
		ReturnRows(host, 2);

		// Act
		ActivityResponse<JArray> response = await host.Activities.ExecuteQueryV2Async("SELECT name FROM t");

		// Assert
		Assert.Equal(2, response.Data!.Count);
	}

	/// <summary>
	/// Verifies that without a limit a large result is returned whole.
	/// </summary>
	[Fact]
	public async Task ExecuteQuery_WithoutALimit_ReturnsEveryRow()
	{
		// Arrange
		using DatabaseTestHost host = new(static options => options.MaxRows = null);
		ReturnRows(host, 10_001);

		// Act
		ActivityResponse<JArray> response = await host.Activities.ExecuteQueryV2Async("SELECT name FROM t");

		// Assert
		Assert.Equal(10_001, response.Data!.Count);
	}

	/// <summary>
	/// Verifies that 10000 rows is the most a query returns when the host sets no limit of its own.
	/// </summary>
	[Fact]
	public async Task ExecuteQuery_UnderTheDefaultLimit_ReturnsTenThousandRows_AndRefusesOneMore()
	{
		// Arrange
		using DatabaseTestHost host = new();
		ReturnRows(host, DatabaseOptions.DEFAULT_MAX_ROWS);

		// Act
		ActivityResponse<JArray> response = await host.Activities.ExecuteQueryV2Async("SELECT name FROM t");
		ReturnRows(host, DatabaseOptions.DEFAULT_MAX_ROWS + 1);
		DurableTaskFailureException exception = await Assert.ThrowsAsync<DurableTaskFailureException>(() => host.Activities.ExecuteQueryV2Async("SELECT name FROM t"));

		// Assert
		Assert.Equal(10_000, response.Data!.Count);
		Assert.Equal("The query returned more rows than DatabaseOptions.MaxRows (10000).", exception.Message);
	}

	/// <summary>
	/// Verifies that a limit below 1 is refused when the activities are created.
	/// </summary>
	/// <param name="maxRows">The limit.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void Constructor_WithALimitBelowOne_Throws(int maxRows)
	{
		// Arrange
		DatabaseOptions options = new() { ConnectionString = "Fake", ProviderName = "fake", MaxRows = maxRows };

		// Act and Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => new DatabaseActivities(options, NullLogger<DatabaseActivities>.Instance, meterFactory: null));
	}

	private static void ReturnRows(DatabaseTestHost host, int count)
	{
		host.Factory.ResultColumns = ["name"];
		host.Factory.ResultRows = [.. Enumerable.Range(0, count).Select(static index => new object?[] { $"row {index}" })];
	}
}
