// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------


namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// Pins the JSON the database activities exchange with an orchestration: the argument array an orchestration schedules an activity with and the response each activity returns.
/// </summary>
/// <remarks>
/// <para>
/// The database activities define no data transfer type of their own. What is stored in the orchestration history is the argument array of a call and the closed
/// <see cref="ActivityResponse{T}"/> an activity returns, so these are the shapes that are compared with the committed golden files and read back from them.
/// Each golden file is named after the activity it belongs to. A change to a golden file is a wire-format change and needs a new activity version.
/// The argument array is replayed through the registered activities instead (see <see cref="DatabaseActivitiesRegistrationTests"/>): the plain converter would turn a date-shaped
/// text into a date, which the activity runner deliberately does not do when it binds arguments.
/// </para>
/// <para>
/// The responses under test are the ones the activities themselves produce over a capturing provider, not hand-built objects, so the golden files also pin the way
/// column values and scalar values are turned into JSON. Every serialization is checked twice: with the shared golden check, and with <see cref="ExactGolden"/>, which compares
/// date-shaped text as text because the shared check reads an offset date and the same instant in UTC as equal.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseActivitiesWireFormatTests
{
	private const string ARGUMENTS_GOLDEN = "DatabaseActivityArguments";
	private const string NON_QUERY_GOLDEN = "DatabaseNonQueryResponse";
	private const string QUERY_GOLDEN = "DatabaseQueryResponse";
	private const string SCALAR_GOLDEN = "DatabaseScalarResponse";
	private const string SCALAR_WITHOUT_RESULT_GOLDEN = "DatabaseScalarWithoutResultResponse";

	/// <summary>
	/// Verifies that the arguments of a database activity call serialize to the committed golden file: text, a date-shaped text that must stay verbatim, numbers, booleans, a null, an array and the command type.
	/// </summary>
	[Fact]
	public void ActivityArguments_Serialized_MatchTheGolden()
	{
		// Arrange
		object?[] arguments =
		[
			"SELECT * FROM jobs WHERE status = @status AND created >= @since AND id = ANY(@ids)",
			new Dictionary<string, object?>
			{
				["status"] = "Active",
				["since"] = "2026-01-01T10:00:00+05:30",
				["ids"] = new JArray(1L, 2L, 3L),
				["limit"] = 100L,
				["archived"] = false,
				["note"] = null,
			},
			CommandType.Text,
		];

		// Act and Assert
		WireGolden.AssertMatches(arguments, ARGUMENTS_GOLDEN);
		WireGolden.AssertTextMatches(WireGolden.Serialize(arguments), ARGUMENTS_GOLDEN);
	}

	/// <summary>
	/// Verifies that the response of a non-query command serializes to the committed golden file.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task NonQueryResponse_Serialized_MatchesTheGolden()
	{
		// Arrange
		using DatabaseTestHost host = new();
		host.Factory.RowsAffected = 7;

		// Act
		ActivityResponse<int> response = await host.Activities.ExecuteNonQueryV2Async("DELETE FROM jobs WHERE created < @cutoff", new() { ["cutoff"] = "2026-01-01T00:00:00Z" });

		// Assert
		WireGolden.AssertMatches(response, NON_QUERY_GOLDEN);
		WireGolden.AssertTextMatches(WireGolden.Serialize(response), NON_QUERY_GOLDEN);
	}

	/// <summary>
	/// Verifies that the non-query response of the golden file reads back as a success with its row count.
	/// </summary>
	[Fact]
	public void NonQueryResponse_ReadFromTheGolden_IsASuccessWithTheRowCount()
	{
		// Act
		ActivityResponse<int> response = WireGolden.ReadGolden<ActivityResponse<int>>(NON_QUERY_GOLDEN);

		// Assert
		Assert.Equal(ActivityCode.Success, response.Code);
		Assert.Equal(7, response.Data);
		Assert.Null(response.Error);
		Assert.Empty(response.AdditionalData);
	}

	/// <summary>
	/// Verifies that the response of a query serializes to the committed golden file: rows with text, number, boolean, date and null columns.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task QueryResponse_Serialized_MatchesTheGolden()
	{
		// Arrange
		using DatabaseTestHost host = new();
		host.Factory.ResultColumns = ["id", "name", "active", "created", "score", "note"];
		host.Factory.ResultRows =
		[
			[1L, "alpha", true, new DateTime(2026, 1, 1, 4, 30, 0, DateTimeKind.Utc), 9.5, DBNull.Value],
			[2L, "beta", false, new DateTime(2026, 2, 3, 0, 0, 0, DateTimeKind.Utc), DBNull.Value, "second row"],
		];

		// Act
		ActivityResponse<JArray> response = await host.Activities.ExecuteQueryV2Async("SELECT id, name, active, created, score, note FROM jobs");

		// Assert
		WireGolden.AssertMatches(response, QUERY_GOLDEN);
		WireGolden.AssertTextMatches(WireGolden.Serialize(response), QUERY_GOLDEN);
	}

	/// <summary>
	/// Verifies that the query response of the golden file reads back with its rows and column values.
	/// </summary>
	[Fact]
	public void QueryResponse_ReadFromTheGolden_HasTheRows()
	{
		// Act
		ActivityResponse<JArray> response = WireGolden.ReadGolden<ActivityResponse<JArray>>(QUERY_GOLDEN);

		// Assert
		Assert.Equal(ActivityCode.Success, response.Code);
		JArray rows = Assert.IsType<JArray>(response.Data);
		Assert.Equal(2, rows.Count);
		JObject first = Assert.IsType<JObject>(rows[0]);
		Assert.Equal(1L, first.Value<long>("id"));
		Assert.Equal("alpha", first.Value<string>("name"));
		Assert.True(first.Value<bool>("active"));
		Assert.Equal(new DateTime(2026, 1, 1, 4, 30, 0, DateTimeKind.Utc), first.Value<DateTime>("created").ToUniversalTime());
		Assert.Equal(JTokenType.Null, first["note"]!.Type);
		JObject second = Assert.IsType<JObject>(rows[1]);
		Assert.Equal(JTokenType.Null, second["score"]!.Type);
		Assert.Equal("second row", second.Value<string>("note"));
	}

	/// <summary>
	/// Verifies that the response of a scalar command with a value serializes to the committed golden file.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ScalarResponse_Serialized_MatchesTheGolden()
	{
		// Arrange
		using DatabaseTestHost host = new();
		host.Factory.ScalarResult = 42L;

		// Act
		ActivityResponse<JToken> response = await host.Activities.ExecuteScalarV2Async("SELECT count(*) FROM jobs");

		// Assert
		WireGolden.AssertMatches(response, SCALAR_GOLDEN);
		WireGolden.AssertTextMatches(WireGolden.Serialize(response), SCALAR_GOLDEN);
	}

	/// <summary>
	/// Verifies that the scalar response of the golden file reads back with its value.
	/// </summary>
	[Fact]
	public void ScalarResponse_ReadFromTheGolden_HasTheValue()
	{
		// Act
		ActivityResponse<JToken> response = WireGolden.ReadGolden<ActivityResponse<JToken>>(SCALAR_GOLDEN);

		// Assert
		Assert.Equal(ActivityCode.Success, response.Code);
		Assert.Equal(42L, Assert.IsType<JValue>(response.Data).Value);
	}

	/// <summary>
	/// Verifies that the response of a scalar command without a result serializes to the committed golden file.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task ScalarResponseWithoutResult_Serialized_MatchesTheGolden()
	{
		// Arrange
		using DatabaseTestHost host = new();
		host.Factory.ScalarResult = null;

		// Act
		ActivityResponse<JToken> response = await host.Activities.ExecuteScalarV2Async("SELECT max(id) FROM jobs WHERE 1 = 0");

		// Assert
		WireGolden.AssertMatches(response, SCALAR_WITHOUT_RESULT_GOLDEN);
		WireGolden.AssertTextMatches(WireGolden.Serialize(response), SCALAR_WITHOUT_RESULT_GOLDEN);
	}

	/// <summary>
	/// Verifies that the scalar response without a result reads back as a success without data.
	/// </summary>
	[Fact]
	public void ScalarResponseWithoutResult_ReadFromTheGolden_IsASuccessWithoutData()
	{
		// Act
		ActivityResponse<JToken> response = WireGolden.ReadGolden<ActivityResponse<JToken>>(SCALAR_WITHOUT_RESULT_GOLDEN);

		// Assert
		Assert.Equal(ActivityCode.Success, response.Code);
		Assert.Null(response.Data);
	}
}
