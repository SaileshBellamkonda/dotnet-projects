// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>Reads one column of texts from the catalog of the database.</summary>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Fixed text, the setup guide of this repository and generated role names.")]
internal static class Catalog
{
	public static async Task<List<string>> TextsAsync(NpgsqlDataSource dataSource, string sql)
	{
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<string> texts = [];
				while (await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))
				{
					texts.Add(reader.GetString(0));
				}

				return texts;
			}
		}
	}
}
