// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Tests of installing a schema past a break against a real PostgreSQL server; see <see cref="BreakFolder"/> for the
/// scripts.
/// </summary>
/// <param name="server">The shared PostgreSQL server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a constant of the tests.")]
public sealed class FullScriptDeploymentTests(DatabaseServerFixture server) : IClassFixture<DatabaseServerFixture>
{
	[Theory]
	[InlineData("")]
	[InlineData("extra")]
	public async Task ApplyAsync_SchemaPastABreak_IsInstalledWithItsFullScriptAsync(string selected)
	{
		ArgumentNullException.ThrowIfNull(selected);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using BreakFolder folder = new(full: true);
		DeploymentRunner runner = new(folder.Source, database);
		await runner.ApplyAsync(["base"], cancellationToken);
		string[] schemas = selected.Length == 0 ? [] : [selected];

		DeploymentPlan plan = await runner.PlanAsync(schemas, cancellationToken);
		DeploymentResult result = await runner.ApplyAsync(schemas, cancellationToken);

		Assert.Contains("extra/full/00002-step.pgsql", plan.Scripts.Select(static script => script.Path));
		Assert.Null(result.Refusal);
		Assert.Null(result.Failure);
		Assert.Empty(result.Notices);
		Assert.Contains("extra/full/00002", result.Applied.Select(static script => script.Id));
		Assert.DoesNotContain("extra/00001", result.Applied.Select(static script => script.Id));
		Assert.True(await IsTrueAsync(database, "SELECT extra.get_version() = 2", cancellationToken));
		Assert.Empty((await runner.PlanAsync(schemas, cancellationToken)).Scripts);
	}

	private static async Task<bool> IsTrueAsync(string database, string sql, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = new(database);
		await using (connection.ConfigureAwait(true))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(true);
			NpgsqlCommand command = new(sql, connection);
			await using (command.ConfigureAwait(true))
			{
				return (bool)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(true))!;
			}
		}
	}
}
