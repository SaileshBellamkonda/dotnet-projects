// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Store;

/// <summary>What a host does at startup with a database whose <c>workflow</c> schema is current, older, or refuses the question.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SchemaVersionCheckDatabaseTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	public async Task Host_WithTheCurrentSchema_Starts_WithoutAWarning()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		NpgsqlDataSource dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
		await using (dataSource.ConfigureAwait(true))
		{
			using SchemaCheckHost host = new(dataSource, static services => Register(services));

			await host.StartAsync(ct).ConfigureAwait(true);

			Assert.True(host.WorkerStarted);
			Assert.Empty(host.Warnings);
		}
	}

	[Theory]
	[InlineData(null)]
	[InlineData("DROP FUNCTION workflow.get_version()")]
	[InlineData("DELETE FROM core.schema_versions WHERE schema_name = 'workflow'")]
	public async Task Host_WithAnOlderSchema_Fails_BeforeAnyWorkerStarts(string? removal)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = removal is null
			? await ScratchDatabase.CreateAsync(fixture.ConnectionString, ct).ConfigureAwait(true)
			: await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			if (removal is not null)
			{
				await SchemaScripts.RunAsync(database.DataSource, removal, ct).ConfigureAwait(true);
			}

			using SchemaCheckHost host = new(database.DataSource, static services => Register(services));

			WorkflowStoreConfigurationException exception = await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(() => host.StartAsync(ct)).ConfigureAwait(true);

			Assert.Contains("version 0", exception.Message, StringComparison.Ordinal);
			Assert.Contains("version 11", exception.Message, StringComparison.Ordinal);
			Assert.Contains("database/postgresql/workflow", exception.Message, StringComparison.Ordinal);
			Assert.DoesNotContain("prerelease", exception.Message, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("rebuilt", exception.Message, StringComparison.OrdinalIgnoreCase);
			Assert.False(host.WorkerStarted);
		}
	}

	[Fact]
	public async Task Host_WithKeyedDataSources_ChecksEachOne()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase empty = await ScratchDatabase.CreateAsync(fixture.ConnectionString, ct).ConfigureAwait(true);
		await using (empty.ConfigureAwait(true))
		{
			NpgsqlDataSource current = NpgsqlDataSource.Create(fixture.ConnectionString);
			await using (current.ConfigureAwait(true))
			{
				using SchemaCheckHost host = new(current, services =>
				{
					services.AddKeyedSingleton("older", empty.DataSource);
					Register(services);
					Register(services, "second", "older");
				});

				WorkflowStoreConfigurationException exception = await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(() => host.StartAsync(ct)).ConfigureAwait(true);

				Assert.Contains("'older'", exception.Message, StringComparison.Ordinal);
			}
		}
	}

	[Fact]
	public async Task Host_WithOnlyTheApiKeyStore_OnAnOlderSchema_Fails()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await SchemaScripts.RunAsync(database.DataSource, "DELETE FROM core.schema_versions WHERE schema_name = 'workflow'", ct).ConfigureAwait(true);
			using SchemaCheckHost host = new(database.DataSource, static services => services.AddPostgreSqlApiKeyStore(static options => options.Pepper = ApiKeyStoreTestPlatform.TEST_PEPPER));
			Assert.SkipUnless(System.Security.Cryptography.HMACSHA3_256.IsSupported, ApiKeyStoreTestPlatform.SKIP_REASON);

			WorkflowStoreConfigurationException exception = await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(() => host.StartAsync(ct)).ConfigureAwait(true);

			Assert.Contains("version 0", exception.Message, StringComparison.Ordinal);
		}
	}

	[Fact]
	public async Task Host_AsARoleWithoutTheGrant_Starts_AndWarns()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			string role = "ungranted_" + Guid.NewGuid().ToString("N");
			await SchemaScripts.RunAsync(database.DataSource, $"CREATE ROLE {role} LOGIN PASSWORD 'ungranted'; GRANT USAGE ON SCHEMA workflow TO {role}", ct).ConfigureAwait(true);
			NpgsqlConnectionStringBuilder connection = new(fixture.ConnectionString) { Database = new NpgsqlConnectionStringBuilder(database.DataSource.ConnectionString).Database, Username = role, Password = "ungranted" };

			await AssertStartsWithAWarningAsync(connection.ConnectionString, ct).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task Host_WhoseLoginFails_Starts_AndWarns()
	{
		NpgsqlConnectionStringBuilder connection = new(fixture.ConnectionString) { Password = "wrong" };

		await AssertStartsWithAWarningAsync(connection.ConnectionString, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	private static async Task AssertStartsWithAWarningAsync(string connectionString, CancellationToken cancellationToken)
	{
		NpgsqlDataSource dataSource = NpgsqlDataSource.Create(connectionString);
		await using (dataSource.ConfigureAwait(false))
		{
			using SchemaCheckHost host = new(dataSource, static services => Register(services));

			await host.StartAsync(cancellationToken).ConfigureAwait(false);

			Assert.True(host.WorkerStarted);
			Assert.Single(host.Warnings);
		}
	}

	private static void Register(IServiceCollection services, string? serviceKey = null, string? dataSourceKey = null)
		=> services.AddPostgreSqlWorkflowStore(static options => options.HubName = "hub", serviceKey, dataSourceKey);

	private async Task<ScratchDatabase> CreateInstalledAsync(CancellationToken cancellationToken)
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, cancellationToken).ConfigureAwait(false);
		foreach (string schema in new[] { "core", "workflow" })
		{
			await SchemaScripts.ReapplyAsync(database.DataSource, schema, cancellationToken).ConfigureAwait(false);
		}

		return database;
	}
}
