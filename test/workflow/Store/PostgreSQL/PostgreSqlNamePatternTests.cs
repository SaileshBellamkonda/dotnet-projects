// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Text.Json;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Holds the SQL name matcher (<c>workflow.fn_name_allowed</c> and <c>workflow.fn_execution_allowed</c>) to the same answers
/// as <see cref="WorkflowNamePatterns"/>: every shared vector of <c>Goldens/WorkflowNamePatternVectors.json</c> is asked of the
/// database, and the cases a vector file cannot hold (a NULL list, a NULL element, a hostile pattern) are tests of their own.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement is a fixed literal of this class; patterns and names are bound parameters.")]
public sealed class PostgreSqlNamePatternTests(PostgreSqlContainerFixture fixture)
{
	private static readonly Dictionary<string, Vector> _vectors = ReadVectors();

	/// <summary>Gets the case descriptions of the shared vectors.</summary>
	/// <value>One row per vector.</value>
	public static TheoryData<string> Cases => [.. _vectors.Keys];

	/// <summary>Gets the case descriptions of the vectors that have no instance id.</summary>
	/// <value>One row per vector.</value>
	public static TheoryData<string> NameCases => [.. _vectors.Values.Where(static vector => vector.InstanceId is null).Select(static vector => vector.Case)];

	[Theory]
	[MemberData(nameof(Cases))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExecutionAllowed_SharedVector_GivesTheExpectedAnswer(string @case)
	{
		Vector vector = _vectors[@case];

		bool allowed = await AskAsync("SELECT workflow.fn_execution_allowed(@patterns, @name, @instance)", vector.Patterns, vector.Name, vector.InstanceId ?? "instance-1").ConfigureAwait(true);

		Assert.Equal(vector.Allowed, allowed);
	}

	// A vector without an instance id is about the name alone, so the name function must answer the same.
	[Theory]
	[MemberData(nameof(NameCases))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NameAllowed_SharedVectorWithoutAnInstanceId_GivesTheExpectedAnswer(string @case)
	{
		Vector vector = _vectors[@case];

		bool allowed = await AskAsync("SELECT workflow.fn_name_allowed(@patterns, @name)", vector.Patterns, vector.Name).ConfigureAwait(true);

		Assert.Equal(vector.Allowed, allowed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NullAndEmptyLists_SelectNothing()
	{
		Assert.False(await AskAsync("SELECT COALESCE(workflow.fn_name_allowed(@patterns, @name), FALSE)", null, "Orders").ConfigureAwait(true));
		Assert.False(await AskAsync("SELECT COALESCE(workflow.fn_execution_allowed(@patterns, @name, @instance), FALSE)", null, "Orders", "instance-1").ConfigureAwait(true));
		Assert.False(await AskAsync("SELECT workflow.fn_name_allowed(@patterns, @name)", [], "Orders").ConfigureAwait(true));
		Assert.False(await AskAsync("SELECT workflow.fn_name_allowed(@patterns, @name)", [], string.Empty).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ANullName_IsNeverAllowed_ForARestrictedOrAnUnrestrictedList()
	{
		Assert.False(await AskAsync("SELECT COALESCE(workflow.fn_name_allowed(@patterns, @name), FALSE)", ["*"], null).ConfigureAwait(true));
		Assert.False(await AskAsync("SELECT COALESCE(workflow.fn_name_allowed(@patterns, @name), FALSE)", ["Orders"], null).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("Orders/x", true)]
	[InlineData("Ledger/1", false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AListWithANullElement_SkipsTheElement_AtAnyPosition(string name, bool expected)
	{
		Assert.Equal(expected, await AskAsync("SELECT workflow.fn_name_allowed(@patterns, @name)", ["Orders/*", null], name).ConfigureAwait(true));
		Assert.Equal(expected, await AskAsync("SELECT workflow.fn_name_allowed(@patterns, @name)", [null, "Orders/*"], name).ConfigureAwait(true));
		Assert.Equal(expected, await AskAsync("SELECT workflow.fn_execution_allowed(@patterns, @name, @instance)", [null, "Orders/*"], name, "instance-1").ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AListWithOnlyANullElement_AllowsNothing_AndAStarBesideOneStillAllowsAll()
	{
		Assert.False(await AskAsync("SELECT workflow.fn_name_allowed(@patterns, @name)", [null], "Orders").ConfigureAwait(true));
		Assert.True(await AskAsync("SELECT workflow.fn_name_allowed(@patterns, @name)", [null, "*"], "Orders").ConfigureAwait(true));
	}

	[Theory]
	[InlineData("Orders", "Orders")]
	[InlineData("Orders/*", "Orders/%")]
	[InlineData("a?c", "a_c")]
	[InlineData("a%_b", "a\\%\\_b")]
	[InlineData("a\\b", "a\\\\b")]
	[InlineData("a\\*", "a\\\\%")]
	[InlineData("a***b**", "a%b%")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ThePatternTranslation_EscapesEveryLikeCharacter_AndCollapsesRunsOfStars(string pattern, string expected)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT workflow.fn_name_pattern_to_like(@pattern)");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("pattern", pattern);

			Assert.Equal(expected, (string?)await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		}
	}

	// Runs of stars are collapsed to one before the pattern becomes a LIKE pattern, and PostgreSQL's LIKE gives up on a whole
	// match as soon as the rest of the pattern cannot fit in the rest of the name, so the cost is bounded by the product of
	// the two lengths. A matcher that backtracked without limit would not finish these.
	[Theory]
	[InlineData(100, 2000)]
	[InlineData(1000, 255)]
	[InlineData(5000, 5000)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHostilePattern_OfManyStarsAgainstALongNameThatDoesNotMatch_AnswersFalseQuickly(int stars, int nameLength)
	{
		string pattern = string.Concat(Enumerable.Repeat("*a", stars)) + "*b";
		Stopwatch watch = Stopwatch.StartNew();

		bool allowed = await AskAsync("SELECT workflow.fn_name_allowed(@patterns, @name)", [pattern], new string('a', nameLength)).ConfigureAwait(true);

		Assert.False(allowed);
		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"The answer took {watch.Elapsed}.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APatternOfOnlyStarsAndQuestionMarks_IsBoundedToo()
	{
		string pattern = string.Concat(Enumerable.Repeat("*?", 2000));
		Stopwatch watch = Stopwatch.StartNew();

		bool allowed = await AskAsync("SELECT workflow.fn_name_allowed(@patterns, @name)", [pattern], new string('a', 1999)).ConfigureAwait(true);

		Assert.False(allowed);
		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"The answer took {watch.Elapsed}.");
	}

	private static Dictionary<string, Vector> ReadVectors()
	{
		string path = Path.Combine(PostgreSqlContainerFixture.FindRepositoryRoot(), "test", "workflow", "Goldens", "WorkflowNamePatternVectors.json");

		Vector[] vectors = JsonSerializer.Deserialize<Vector[]>(File.ReadAllText(path), JsonSerializerOptions.Web)!;

		return vectors.ToDictionary(static vector => vector.Case, StringComparer.Ordinal);
	}

	private async Task<bool> AskAsync(string sql, string?[]? patterns, string? name, string? instanceId = null)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.Add(new NpgsqlParameter("patterns", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)patterns ?? DBNull.Value });
			_ = command.Parameters.Add(new NpgsqlParameter("name", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)name ?? DBNull.Value });
			if (sql.Contains("@instance", StringComparison.Ordinal))
			{
				_ = command.Parameters.Add(new NpgsqlParameter("instance", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)instanceId ?? DBNull.Value });
			}

			return (bool)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the JSON serializer.")]
	private sealed record Vector(string Case, string[] Patterns, string Name, bool Allowed, string? InstanceId = null);
}
