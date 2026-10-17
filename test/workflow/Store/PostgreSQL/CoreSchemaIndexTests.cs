// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Pins the indexes and the link table of <c>core</c>: only indexes that serve a query or a constraint exist, an
/// application name is unique among active applications, and <c>core.group_members</c> records who added a row.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement in this file is fixed text; the values travel as parameters.")]
public sealed class CoreSchemaIndexTests(PostgreSqlContainerFixture fixture)
{
	private const string UNIQUE_VIOLATION = "23505";

	private const string INDEX_DEFINITION = "SELECT indexdef FROM pg_catalog.pg_indexes WHERE schemaname = 'core' AND indexname = @value";

	[Theory]
	[InlineData("idx_audit_table_row_last_accessed_last_accessed_at")]
	[InlineData("idx_audit_table_row_last_accessed_schema_table_time")]
	[InlineData("idx_audit_table_row_last_accessed_table_schema")]
	[InlineData("idx_users_active")]
	[InlineData("idx_groups_active")]
	[InlineData("idx_applications_active")]
	[InlineData("idx_users_metadata")]
	[InlineData("idx_groups_metadata")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Index_ThatServesNoQuery_DoesNotExist(string indexName)
	{
		Assert.Empty(await QueryTextsAsync(INDEX_DEFINITION, indexName));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GroupMembers_IsIndexedOnItsUserColumn()
	{
		string definition = Assert.Single(await QueryTextsAsync(INDEX_DEFINITION, "idx_group_members_user_id"));

		Assert.EndsWith("ON core.group_members USING btree (user_id)", definition, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplicationNameIndex_IsUniqueAmongActiveApplications()
	{
		string definition = Assert.Single(await QueryTextsAsync(INDEX_DEFINITION, "idx_applications_name"));

		Assert.StartsWith("CREATE UNIQUE INDEX", definition, StringComparison.Ordinal);
		Assert.EndsWith("(name) WHERE is_active", definition, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplicationMetadataIndex_CoversInactiveApplicationsToo()
	{
		string definition = Assert.Single(await QueryTextsAsync(INDEX_DEFINITION, "idx_applications_metadata"));

		Assert.DoesNotContain("WHERE", definition, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GroupMembers_CarriesCreationColumnsOnly()
	{
		List<string> columns = await QueryTextsAsync(
			"""
			SELECT attname::TEXT
			FROM pg_catalog.pg_attribute
			WHERE attrelid = @value::REGCLASS AND attnum > 0 AND NOT attisdropped
			ORDER BY 1
			""",
			"core.group_members");

		Assert.Equal(["created_at", "created_by", "group_id", "user_id"], columns);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GroupMembers_RecordsTheCreator_WithoutTheCallerNamingTheColumns()
	{
		const string sql = """
			WITH new_group AS (INSERT INTO core.groups (name) VALUES (@value) RETURNING id),
				new_user AS (INSERT INTO core.users (user_id, email) VALUES (left(@value, 63), 'member@example.com') RETURNING id)
			INSERT INTO core.group_members (group_id, user_id)
			SELECT new_group.id, new_user.id FROM new_group, new_user
			RETURNING created_by
			""";

		string creator = Assert.Single(await QueryTextsAsync(sql, "member-" + Guid.NewGuid().ToString("N")));

		Assert.NotEmpty(creator);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplicationName_CanBeReused_AfterTheEarlierApplicationIsInactive()
	{
		string name = "reuse-" + Guid.NewGuid().ToString("N");

		await QueryTextsAsync("INSERT INTO core.applications (name, is_active) VALUES (@value, FALSE) RETURNING name", name);
		await QueryTextsAsync("INSERT INTO core.applications (name) VALUES (@value) RETURNING name", name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplicationName_IsRejected_WhenAnActiveApplicationHasIt()
	{
		const string sql = "INSERT INTO core.applications (name) VALUES (@value) RETURNING name";
		string name = "taken-" + Guid.NewGuid().ToString("N");
		await QueryTextsAsync(sql, name);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => QueryTextsAsync(sql, name));

		Assert.Equal(UNIQUE_VIOLATION, exception.SqlState);
	}

	private async Task<List<string>> QueryTextsAsync(string sql, string value)
	{
		List<string> texts = [];

		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("value", value);

			NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				while (await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))
				{
					texts.Add(reader.GetString(0));
				}
			}
		}

		return texts;
	}
}
