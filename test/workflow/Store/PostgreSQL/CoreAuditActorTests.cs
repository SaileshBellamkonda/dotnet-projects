// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves the actor that <c>core</c> records in <c>created_by</c> and <c>updated_by</c>: the <c>app.user</c> setting,
/// else the <c>application_name</c> of the connection, else the database login.
/// </summary>
/// <remarks>
/// Every test works inside a transaction that is rolled back, with transaction-local settings, so nothing it sets or
/// writes outlives it.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement in this file is fixed text; the values travel as parameters.")]
public sealed class CoreAuditActorTests(PostgreSqlContainerFixture fixture)
{
	private const string INSERT_APPLICATION = "INSERT INTO core.applications (name) VALUES (@name) RETURNING created_by";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Insert_RecordsAppUser_WhenItIsSet()
	{
		string actor = await RunWithSettingsAsync("alice", "billing-service", INSERT_APPLICATION);

		Assert.Equal("alice", actor);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Insert_RecordsTheApplicationName_WhenAppUserIsNotSet()
	{
		string actor = await RunWithSettingsAsync(string.Empty, "billing-service", INSERT_APPLICATION);

		Assert.Equal("billing-service", actor);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Insert_RecordsTheLogin_WhenNeitherSettingIsSet()
	{
		string actor = await RunWithSettingsAsync(string.Empty, string.Empty, INSERT_APPLICATION);
		string login = await RunWithSettingsAsync(string.Empty, string.Empty, "SELECT session_user::TEXT WHERE @name IS NOT NULL");

		Assert.Equal(login, actor);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Update_RecordsAppUser_ThroughTheAuditTrigger()
	{
		// The row is inserted by another actor first, so that only the trigger can have written the expected one.
		const string sql = """
			INSERT INTO core.applications (name, created_by, updated_by) VALUES (@name, 'seed', 'seed');
			UPDATE core.applications SET description = 'changed' WHERE name = @name RETURNING updated_by
			""";

		string actor = await RunWithSettingsAsync("bob", "billing-service", sql);

		Assert.Equal("bob", actor);
	}

	/// <summary>
	/// Runs one statement in a rolled-back transaction after setting both actor settings, and returns its single value.
	/// </summary>
	/// <param name="appUser">The value of <c>app.user</c>; empty counts as not set.</param>
	/// <param name="applicationName">The value of <c>application_name</c>; empty counts as not set.</param>
	/// <param name="sql">The statement, which takes a unique application name as <c>@name</c>.</param>
	/// <returns>The first column of the first row.</returns>
	private async Task<string> RunWithSettingsAsync(string appUser, string applicationName, string sql)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			await using (transaction.ConfigureAwait(false))
			{
				NpgsqlCommand settings = new("SELECT set_config('app.user', @user, true), set_config('application_name', @application, true)", connection, transaction);
				await using (settings.ConfigureAwait(false))
				{
					settings.Parameters.AddWithValue("user", appUser);
					settings.Parameters.AddWithValue("application", applicationName);
					await settings.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
				}

				NpgsqlCommand command = new(sql, connection, transaction);
				await using (command.ConfigureAwait(false))
				{
					command.Parameters.AddWithValue("name", "actor-" + Guid.NewGuid().ToString("N"));
					object? value = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

					return Assert.IsType<string>(value);
				}
			}
		}
	}
}
