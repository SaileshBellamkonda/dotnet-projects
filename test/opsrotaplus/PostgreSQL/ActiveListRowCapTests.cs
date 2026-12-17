// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves the active-list queries read at most the row cap, in a stable order, and fail instead of returning part of a
/// longer list.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL container. The lists cover whole tables, so every case builds a database of its own in the
/// shared container, with a cap small enough to reach.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is this repo's own schema scripts and fixed literals of this class; nothing is user input.")]
public sealed class ActiveListRowCapTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	private const int CAP = 3;

	[Theory]
	[InlineData(nameof(IOpsRotaPlusDataOperations.GetActiveUsersAsync))]
	[InlineData(nameof(IOpsRotaPlusDataOperations.GetActiveUserIdsAsync))]
	[InlineData(nameof(IOpsRotaPlusDataOperations.GetActiveGroupsAsync))]
	[InlineData(nameof(IOpsRotaPlusDataOperations.GetActiveGroupIdsAsync))]
	[InlineData(nameof(IOpsRotaPlusDataOperations.GetActiveAssignmentGroupsAsync))]
	[InlineData(nameof(IOpsRotaPlusDataOperations.GetActiveEscalationMatricesAsync))]
	[InlineData(nameof(IOpsRotaPlusDataOperations.GetActiveAutomationRulesAsync))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ActiveList_ReturnsUpToTheCapInOrder_AndThrowsBeyondIt(string method)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		(string insert, string expectedOrder) = Statements(method);
		NpgsqlDataSource dataSource = await CreateDatabaseAsync(cancellationToken).ConfigureAwait(true);
		await using (dataSource.ConfigureAwait(true))
		{
			OpsRotaPlusDataOperations dataOperations = new(dataSource, logger: null) { MaxActiveRows = CAP };
			for (int number = CAP; number > 0; number--)
			{
				await ExecuteAsync(dataSource, insert, number, isActive: true, cancellationToken).ConfigureAwait(true);
			}

			await ExecuteAsync(dataSource, insert, CAP + 1, isActive: false, cancellationToken).ConfigureAwait(true);

			IReadOnlyList<Guid> listed = await ListAsync(dataOperations, method, cancellationToken).ConfigureAwait(true);

			Assert.Equal(await ReadIdsAsync(dataSource, expectedOrder, cancellationToken).ConfigureAwait(true), listed);
			Assert.Equal(CAP, listed.Count);

			await ExecuteAsync(dataSource, insert, CAP + 2, isActive: true, cancellationToken).ConfigureAwait(true);

			InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
				() => ListAsync(dataOperations, method, cancellationToken)).ConfigureAwait(true);
			Assert.Contains(method, exception.Message, StringComparison.Ordinal);
			Assert.Contains($"{CAP}", exception.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// The insert of one row (<c>$1</c> a number that makes it unique, <c>$2</c> its active flag) and the query that lists
	/// the active identifiers in the order the method must return them.
	/// </summary>
	private static (string Insert, string ExpectedOrder) Statements(string method) => method switch
	{
		nameof(IOpsRotaPlusDataOperations.GetActiveUsersAsync) or nameof(IOpsRotaPlusDataOperations.GetActiveUserIdsAsync) => (
			"INSERT INTO core.users (user_id, email, is_active) VALUES ('user-' || $1, 'user-' || $1 || '@example.com', $2)",
			"SELECT id FROM core.users WHERE is_active ORDER BY id"),
		nameof(IOpsRotaPlusDataOperations.GetActiveGroupsAsync) or nameof(IOpsRotaPlusDataOperations.GetActiveGroupIdsAsync) => (
			"INSERT INTO core.groups (name, is_active) VALUES ('group-' || $1, $2)",
			"SELECT id FROM core.groups WHERE is_active ORDER BY id"),
		nameof(IOpsRotaPlusDataOperations.GetActiveAssignmentGroupsAsync) => (
			"INSERT INTO opsrotaplus.assignment_groups (group_id, group_name, is_active) VALUES ('group-' || $1, 'group-' || $1, $2)",
			"SELECT id FROM opsrotaplus.assignment_groups WHERE is_active ORDER BY id"),
		nameof(IOpsRotaPlusDataOperations.GetActiveEscalationMatricesAsync) => (
			"""
			WITH owner AS (
				INSERT INTO opsrotaplus.assignment_groups (group_id, group_name) VALUES ('owner-' || $1, 'owner-' || $1) RETURNING id
			)
			INSERT INTO opsrotaplus.escalation_matrix (assignment_group_id, level, action, target_group_id, is_active)
			SELECT owner.id, $1, 'reassign', owner.id, $2 FROM owner
			""",
			"SELECT id FROM opsrotaplus.escalation_matrix WHERE is_active ORDER BY assignment_group_id, level, id"),
		nameof(IOpsRotaPlusDataOperations.GetActiveAutomationRulesAsync) => (
			"""INSERT INTO opsrotaplus.automation_rules (sort_order, tool, tool_config, is_active) VALUES ($1, 'ansible', '{"job_template_id":1}', $2)""",
			"SELECT id FROM opsrotaplus.automation_rules WHERE is_active ORDER BY sort_order, id"),
		_ => throw new ArgumentOutOfRangeException(nameof(method), method, "No statements for this method."),
	};

	private static async Task<IReadOnlyList<Guid>> ListAsync(OpsRotaPlusDataOperations dataOperations, string method, CancellationToken cancellationToken)
		=> method switch
		{
			nameof(IOpsRotaPlusDataOperations.GetActiveUsersAsync) =>
				[.. (await dataOperations.GetActiveUsersAsync(cancellationToken).ConfigureAwait(false)).Select(user => user.Id)],
			nameof(IOpsRotaPlusDataOperations.GetActiveUserIdsAsync) =>
				await dataOperations.GetActiveUserIdsAsync(cancellationToken).ConfigureAwait(false),
			nameof(IOpsRotaPlusDataOperations.GetActiveGroupsAsync) =>
				[.. (await dataOperations.GetActiveGroupsAsync(cancellationToken).ConfigureAwait(false)).Select(group => group.Id)],
			nameof(IOpsRotaPlusDataOperations.GetActiveGroupIdsAsync) =>
				await dataOperations.GetActiveGroupIdsAsync(cancellationToken).ConfigureAwait(false),
			nameof(IOpsRotaPlusDataOperations.GetActiveAssignmentGroupsAsync) =>
				[.. (await dataOperations.GetActiveAssignmentGroupsAsync(cancellationToken).ConfigureAwait(false)).Select(group => group.Id)],
			nameof(IOpsRotaPlusDataOperations.GetActiveEscalationMatricesAsync) =>
				[.. (await dataOperations.GetActiveEscalationMatricesAsync(cancellationToken).ConfigureAwait(false)).Select(matrix => matrix.Id)],
			_ =>
				[.. (await dataOperations.GetActiveAutomationRulesAsync(cancellationToken).ConfigureAwait(false)).Select(rule => rule.Id)],
		};

	/// <summary>Creates an empty database in the shared container and applies the scripts of the two schemas to it.</summary>
	private async Task<NpgsqlDataSource> CreateDatabaseAsync(CancellationToken cancellationToken)
	{
		string database = $"row_cap_{Guid.NewGuid():N}";
		NpgsqlCommand create = fixture.DataSource.CreateCommand($"CREATE DATABASE {database}");
		await using (create.ConfigureAwait(false))
		{
			_ = await create.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}

		NpgsqlConnectionStringBuilder connectionString = new(fixture.ConnectionString) { Database = database };
		NpgsqlDataSource dataSource = new NpgsqlDataSourceBuilder(connectionString.ConnectionString).Build();
		foreach (string schema in new[] { "core", "opsrotaplus" })
		{
			foreach (string script in await OpsRotaPlusPostgreSqlContainerFixture.ReadSchemaScriptsAsync(schema, cancellationToken).ConfigureAwait(false))
			{
				NpgsqlCommand apply = dataSource.CreateCommand(script);
				await using (apply.ConfigureAwait(false))
				{
					_ = await apply.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				}
			}
		}

		return dataSource;
	}

	private static async Task ExecuteAsync(NpgsqlDataSource dataSource, string sql, int number, bool isActive, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = number });
			_ = command.Parameters.Add(new NpgsqlParameter<bool> { TypedValue = isActive });
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task<IReadOnlyList<Guid>> ReadIdsAsync(NpgsqlDataSource dataSource, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<Guid> ids = [];
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					ids.Add(reader.GetGuid(0));
				}

				return ids;
			}
		}
	}
}
