// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves that <c>CORE.FN_SEARCH_APPLICATIONS</c> treats its argument as plain text: ordinary input such as two words
/// separated by a space must match, not raise a <c>tsquery</c> syntax error.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement in this file is fixed text; the values travel as parameters.")]
public sealed class CoreApplicationSearchTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Search_MatchesAllWordsOfAPlainTextQuery()
	{
		string marker = "zebrafinch" + Guid.NewGuid().ToString("N")[..8];
		string name = $"{marker} gateway";

		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(true))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

			NpgsqlCommand insert = new("INSERT INTO CORE.APPLICATIONS (NAME, DESCRIPTION) VALUES (@name, 'configuration service')", connection);
			await using (insert.ConfigureAwait(true))
			{
				insert.Parameters.AddWithValue("name", name);
				await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
			}

			NpgsqlCommand search = new("SELECT NAME FROM CORE.FN_SEARCH_APPLICATIONS(@query)", connection);
			await using (search.ConfigureAwait(true))
			{
				search.Parameters.AddWithValue("query", $"{marker} gateway");
				NpgsqlDataReader reader = await search.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
				await using (reader.ConfigureAwait(true))
				{
					Assert.True(await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), "The plain-text query found no application.");
					Assert.Equal(name, reader.GetString(0));
				}
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Search_TreatsTsqueryOperatorsAsText()
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(true))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

			NpgsqlCommand search = new("SELECT COUNT(*) FROM CORE.FN_SEARCH_APPLICATIONS(@query)", connection);
			await using (search.ConfigureAwait(true))
			{
				search.Parameters.AddWithValue("query", "alpha & (beta | !gamma");
				object? count = await search.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
				Assert.Equal(0L, count);
			}
		}
	}
}
