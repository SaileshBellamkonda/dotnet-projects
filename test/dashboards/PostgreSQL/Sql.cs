// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>Calls the routines of the schema as a given user, without the store.</summary>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Fixed text and this repository's scripts; nothing is user input.")]
internal static class Sql
{
	/// <summary>A user as the routines are told of one.</summary>
	internal sealed record User(string Subject, string Issuer = "https://id.example", string[]? Roles = null, bool Administrator = false);

	public static string NewTenant() => "tenant-" + Guid.NewGuid().ToString("N");

	public static async Task<Guid> CreateAsync(NpgsqlDataSource dataSource, string tenant, User user, string name = "Board", string definition = "{}")
	{
		NpgsqlCommand command = dataSource.CreateCommand("CALL dashboards.sp_create_dashboard(@tenant, @issuer, @subject, @name, '', @definition::jsonb, 1, NULL)");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("tenant", tenant);
			_ = command.Parameters.AddWithValue("issuer", user.Issuer);
			_ = command.Parameters.AddWithValue("subject", user.Subject);
			_ = command.Parameters.AddWithValue("name", name);
			_ = command.Parameters.AddWithValue("definition", definition);

			return (Guid)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		}
	}

	/// <summary>Runs a routine whose first five parameters name the tenant and the user, then the dashboard and the rest.</summary>
	/// <returns>A <see cref="Task{TResult}"/> that returns the rows returned.</returns>
	public static async Task<List<object[]>> CallAsync(NpgsqlDataSource dataSource, string sql, string tenant, User user, Guid? id = null)
	{
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("tenant", tenant);
			_ = command.Parameters.AddWithValue("issuer", user.Issuer);
			_ = command.Parameters.AddWithValue("subject", user.Subject);
			_ = command.Parameters.AddWithValue("roles", user.Roles ?? []);
			_ = command.Parameters.AddWithValue("admin", user.Administrator);
			if (id is not null)
			{
				_ = command.Parameters.AddWithValue("id", id.Value);
			}

			List<object[]> rows = [];
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				while (await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))
				{
					object[] row = new object[reader.FieldCount];
					_ = reader.GetValues(row);
					rows.Add(row);
				}
			}

			return rows;
		}
	}

	private const string WHO = "@tenant, @issuer, @subject, @roles, @admin";

	public static Task<List<object[]>> ListAsync(NpgsqlDataSource dataSource, string tenant, User user)
		=> CallAsync(dataSource, $"SELECT id FROM dashboards.fn_list_dashboards({WHO})", tenant, user);

	public static Task<List<object[]>> GetAsync(NpgsqlDataSource dataSource, string tenant, User user, Guid id)
		=> CallAsync(dataSource, $"SELECT name, version, permission, updated_by FROM dashboards.fn_get_dashboard({WHO}, @id)", tenant, user, id);

	public static Task<List<object[]>> UpdateAsync(NpgsqlDataSource dataSource, string tenant, User user, Guid id, long version = 1, string name = "Changed")
		=> CallAsync(dataSource, $"CALL dashboards.sp_update_dashboard({WHO}, @id, {version.ToString(CultureInfo.InvariantCulture)}, '{name}', '', '{{}}'::jsonb, 1, 20)", tenant, user, id);

	public static Task<List<object[]>> DeleteAsync(NpgsqlDataSource dataSource, string tenant, User user, Guid id)
		=> CallAsync(dataSource, $"CALL dashboards.sp_delete_dashboard({WHO}, @id)", tenant, user, id);

	public static Task<List<object[]>> SharesAsync(NpgsqlDataSource dataSource, string tenant, User user, Guid id)
		=> CallAsync(dataSource, $"SELECT principal_kind, principal, permission FROM dashboards.fn_list_dashboard_shares({WHO}, @id)", tenant, user, id);

	/// <summary>Sets one share: with a role, or with everyone where <paramref name="role"/> is <see langword="null"/>.</summary>
	public static Task<List<object[]>> ShareAsync(NpgsqlDataSource dataSource, string tenant, User user, Guid id, string? role, string permission)
	{
		string kind = role is null ? "everyone" : "role";
		string principal = role is null ? "NULL" : $"'{role}'";

		return CallAsync(dataSource, $"CALL dashboards.sp_set_dashboard_shares({WHO}, @id, ARRAY['{kind}'], ARRAY[{principal}]::text[], ARRAY['{permission}'])", tenant, user, id);
	}

	public static Task<List<object[]>> PreferAsync(NpgsqlDataSource dataSource, string tenant, User user, Guid id)
		=> CallAsync(dataSource, $"CALL dashboards.sp_set_dashboard_preference({WHO}, @id, true, true)", tenant, user, id);

	public static Task<List<object[]>> RevisionsAsync(NpgsqlDataSource dataSource, string tenant, User user, Guid id)
		=> CallAsync(dataSource, $"SELECT version, created_by FROM dashboards.fn_list_dashboard_revisions({WHO}, @id)", tenant, user, id);

	public static Task<List<object[]>> RevisionAsync(NpgsqlDataSource dataSource, string tenant, User user, Guid id)
		=> CallAsync(dataSource, $"SELECT name FROM dashboards.fn_get_dashboard_revision({WHO}, @id, 1)", tenant, user, id);
}
