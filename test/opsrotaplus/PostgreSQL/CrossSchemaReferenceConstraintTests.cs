// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves <c>OPSROTAPLUS.SHIFT_ROSTER.USER_ID</c> and <c>OPSROTAPLUS.ESCALATION_MATRIX.TARGET_USER_ID</c> reject
/// the zero UUID after their cross-schema <c>FOREIGN KEY ... REFERENCES CORE.USERS</c> constraints were replaced
/// with the logical-reference + <c>CHECK</c> pattern <c>docs/dev/sql.md</c> requires (already used correctly for
/// <c>LOGGING.LOGS.APPLICATION_ID</c>).
/// </summary>
/// <remarks>
/// Exercises the schema directly via raw SQL against <see cref="OpsRotaPlusPostgreSqlContainerFixture.DataSource"/>,
/// not <c>OpsRotaPlusDataOperations</c> - neither column has a corresponding write path there yet, and this is a
/// schema-level correctness question (does the <c>CHECK</c> constraint actually reject/allow what it should),
/// not an application-logic one.
/// </remarks>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class CrossSchemaReferenceConstraintTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	private const string ZeroGuid = "00000000-0000-0000-0000-000000000000";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ShiftRoster_WithTheZeroUuidAsUserId_IsRejected()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await InsertAssignmentGroupAsync(cancellationToken).ConfigureAwait(true);

		await using NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await connection.OpenAsync(cancellationToken).ConfigureAwait(true);

		await using NpgsqlCommand command = connection.CreateCommand();
		command.CommandText = """
			INSERT INTO OPSROTAPLUS.SHIFT_ROSTER (ASSIGNMENT_GROUP_ID, USER_ID, START_TIME, END_TIME)
			VALUES (@GROUP_ID, @USER_ID, NOW(), NOW() + INTERVAL '1 hour')
			""";
		command.Parameters.AddWithValue("@GROUP_ID", groupId);
		command.Parameters.AddWithValue("@USER_ID", Guid.Parse(ZeroGuid));

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => command.ExecuteNonQueryAsync(cancellationToken)).ConfigureAwait(true);
		Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ShiftRoster_WithARealUserId_Succeeds()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await InsertAssignmentGroupAsync(cancellationToken).ConfigureAwait(true);

		await using NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await connection.OpenAsync(cancellationToken).ConfigureAwait(true);

		await using NpgsqlCommand command = connection.CreateCommand();
		command.CommandText = """
			INSERT INTO OPSROTAPLUS.SHIFT_ROSTER (ASSIGNMENT_GROUP_ID, USER_ID, START_TIME, END_TIME)
			VALUES (@GROUP_ID, @USER_ID, NOW(), NOW() + INTERVAL '1 hour')
			""";
		command.Parameters.AddWithValue("@GROUP_ID", groupId);
		command.Parameters.AddWithValue("@USER_ID", Guid.NewGuid());

		int rowsAffected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(true);
		Assert.Equal(1, rowsAffected);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EscalationMatrix_WithTheZeroUuidAsTargetUserId_IsRejected()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await InsertAssignmentGroupAsync(cancellationToken).ConfigureAwait(true);

		await using NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await connection.OpenAsync(cancellationToken).ConfigureAwait(true);

		await using NpgsqlCommand command = connection.CreateCommand();
		command.CommandText = """
			INSERT INTO OPSROTAPLUS.ESCALATION_MATRIX (ASSIGNMENT_GROUP_ID, ACTION, TARGET_USER_ID, NOTIFICATION_TYPE)
			VALUES (@GROUP_ID, 'notify', @TARGET_USER_ID, 'sms')
			""";
		command.Parameters.AddWithValue("@GROUP_ID", groupId);
		command.Parameters.AddWithValue("@TARGET_USER_ID", Guid.Parse(ZeroGuid));

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => command.ExecuteNonQueryAsync(cancellationToken)).ConfigureAwait(true);
		Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EscalationMatrix_WithNoTargetUserIdAndAGroupInstead_Succeeds()
	{
		// TARGET_USER_ID stays NULL here (CHK_ESCALATION_TARGET requires exactly one of TARGET_USER_ID/
		// TARGET_GROUP_ID) - proves the zero-UUID CHECK correctly still allows NULL, not just non-zero values.
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await InsertAssignmentGroupAsync(cancellationToken).ConfigureAwait(true);

		await using NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await connection.OpenAsync(cancellationToken).ConfigureAwait(true);

		await using NpgsqlCommand command = connection.CreateCommand();
		command.CommandText = """
			INSERT INTO OPSROTAPLUS.ESCALATION_MATRIX (ASSIGNMENT_GROUP_ID, ACTION, TARGET_GROUP_ID)
			VALUES (@GROUP_ID, 'reassign', @TARGET_GROUP_ID)
			""";
		command.Parameters.AddWithValue("@GROUP_ID", groupId);
		command.Parameters.AddWithValue("@TARGET_GROUP_ID", groupId);

		int rowsAffected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(true);
		Assert.Equal(1, rowsAffected);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EscalationTargetGroupTrigger_PinsItsSearchPath()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		await using NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await connection.OpenAsync(cancellationToken).ConfigureAwait(true);

		await using NpgsqlCommand command = connection.CreateCommand();
		command.CommandText = """
			SELECT COALESCE(P.PROCONFIG, ARRAY[]::TEXT[])
			FROM PG_CATALOG.PG_PROC P
			JOIN PG_CATALOG.PG_NAMESPACE N ON N.OID = P.PRONAMESPACE
			WHERE N.NSPNAME = 'opsrotaplus' AND P.PRONAME = 'check_escalation_target_group_fk'
			""";

		string[]? settings = (string[]?)await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(true);

		Assert.NotNull(settings);
		Assert.Contains("search_path=opsrotaplus, core, pg_temp", settings);
	}

	private async Task<Guid> InsertAssignmentGroupAsync(CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = connection.CreateCommand();
			await using (command.ConfigureAwait(false))
			{
				command.CommandText = """
					INSERT INTO OPSROTAPLUS.ASSIGNMENT_GROUPS (GROUP_ID, GROUP_NAME)
					VALUES (@GROUP_ID, @GROUP_NAME)
					RETURNING ID
					""";
				string unique = Guid.NewGuid().ToString("N");
				command.Parameters.AddWithValue("@GROUP_ID", $"group-{unique}");
				command.Parameters.AddWithValue("@GROUP_NAME", $"Cross-schema constraint test group {unique}");

				object? result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
				return (Guid)result!;
			}
		}
	}
}
