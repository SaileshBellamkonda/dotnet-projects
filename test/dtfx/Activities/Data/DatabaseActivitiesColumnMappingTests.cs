// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// Tests of how the query activity maps the columns of a result set to the properties of the row objects.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseActivitiesColumnMappingTests
{
	/// <summary>
	/// Verifies that a result set that returns the same column name twice (a join of two tables that both have an <c>id</c>) fails with a message that names the column, not with the error of the JSON object.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ExecuteQueryV2Async_WithADuplicateColumnName_FailsNamingTheColumn()
	{
		// Arrange
		using DatabaseTestHost host = new();
		host.Factory.ResultColumns = ["id", "name", "id"];
		host.Factory.ResultRows = [[1L, "alpha", 2L]];

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => host.Activities.ExecuteQueryV2Async("SELECT a.id, a.name, b.id FROM a JOIN b ON 1 = 1"));

		// Assert
		Assert.IsType<InvalidOperationException>(failure.InnerException);
		Assert.Contains("'id'", failure.Message, StringComparison.Ordinal);
		Assert.Contains("more than once", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a column without a name (an expression without an alias) fails with a message that gives its position.
	/// </summary>
	/// <param name="name">The empty or blank column name.</param>
	/// <returns>A task that completes when the test has finished.</returns>
	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	public async Task ExecuteQueryV2Async_WithAColumnWithoutAName_FailsNamingThePosition(string name)
	{
		// Arrange
		using DatabaseTestHost host = new();
		host.Factory.ResultColumns = ["id", name];
		host.Factory.ResultRows = [[1L, 2L]];

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => host.Activities.ExecuteQueryV2Async("SELECT id, 1 + 1 FROM t"));

		// Assert
		Assert.IsType<InvalidOperationException>(failure.InnerException);
		Assert.Contains("Column 2", failure.Message, StringComparison.Ordinal);
		Assert.Contains("has no name", failure.Message, StringComparison.Ordinal);
	}
}
