// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>A schema that depends on <c>core</c>: the version contract, and refusal when <c>core</c> is missing or too old.</summary>
/// <param name="connectionString">Gives the container's superuser connection string, or skips the test without an engine.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test classes derive from it.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is this repo's own scripts and fixed literals; nothing is user input.")]
public abstract class DependentSchemaVersionContractTests(Func<string> connectionString) : SchemaVersionContractTests(connectionString)
{
	[Fact]
	public async Task Baseline_OnAnEmptyDatabase_IsRefused()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateEmptyAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await AssertBaselineRefusedAsync(database, ct).ConfigureAwait(true);
		}
	}

	[Theory]
	[InlineData("DROP FUNCTION IF EXISTS core.get_version()")]
	[InlineData("DROP TABLE IF EXISTS core.schema_versions")]
	public async Task Baseline_OnACoreWithoutItsVersion_IsRefused(string removal)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateEmptyAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await InstallAsync(database, "core", ct).ConfigureAwait(true);
			await SchemaScripts.RunAsync(database.DataSource, removal, ct).ConfigureAwait(true);

			await AssertBaselineRefusedAsync(database, ct).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task NextScript_NeedingANewerCore_IsRefused_AndChangesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			IReadOnlyList<(int Version, string Script, string AppliedBy)> before = await ReadHistoryAsync(database, ct).ConfigureAwait(true);
			int tooNew = SchemaScripts.List("core")[^1].Number + 1;
			int next = SchemaScripts.List(Schema)[^1].Number + 1;

			PostgresException refused = await Assert.ThrowsAsync<PostgresException>(
				() => RunThrowawayAsync(database, next, ct, requiredCore: tooNew)).ConfigureAwait(true);

			Assert.Equal(BAD_DEPENDENCY, refused.SqlState);
			Assert.Equal(before, await ReadHistoryAsync(database, ct).ConfigureAwait(true));
			Assert.Equal("false", await ReadTextAsync(database, $"SELECT (to_regclass('{Schema}.order_probe_{next}') IS NOT NULL)::TEXT", ct).ConfigureAwait(true));
		}
	}

	private async Task AssertBaselineRefusedAsync(ScratchDatabase database, CancellationToken cancellationToken)
	{
		string baseline = SchemaScripts.List(Schema)[0].Path;

		PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => RunFileAsync(database, baseline, cancellationToken)).ConfigureAwait(true);

		Assert.Equal(BAD_DEPENDENCY, refused.SqlState);
		Assert.Equal("false", await ReadTextAsync(database, $"SELECT (to_regnamespace('{Schema}') IS NOT NULL)::TEXT", cancellationToken).ConfigureAwait(true));
	}
}

