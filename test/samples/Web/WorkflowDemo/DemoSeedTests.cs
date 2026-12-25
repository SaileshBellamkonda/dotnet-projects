// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

using Npgsql;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// The demo on a database it is given, which outlives it: another database of the same server, so that no other test's
/// workers share its hubs.
/// </summary>
[Trait("Category", "Docker")]
[Collection(DemoCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DemoSeedTests(DemoFixture fixture)
{
	[Fact]
	public async Task AGivenDatabaseWithoutTheSchema_StopsTheDemoAndIsLeftAlone()
	{
		string connectionString = await CreateDatabaseAsync();

		DemoStartupException exception = await Assert.ThrowsAsync<DemoStartupException>(
			() => Program.StartAsync(Arguments(connectionString), cancellationToken: TestContext.Current.CancellationToken));

		Assert.Contains("docs/guide/database-setup.md", exception.Message, StringComparison.Ordinal);
		Assert.Equal(0L, await ScalarAsync(connectionString, "SELECT count(*) FROM pg_namespace WHERE nspname IN ('core', 'workflow')"));
	}

	[Fact]
	public async Task TheSeededRuns_ReachTheirStates_AndASecondStartAddsNone()
	{
		string connectionString = await CreateDatabaseAsync();
		await DemoPostgreSql.ApplySchemaAsync(connectionString, TestContext.Current.CancellationToken);

		List<string> first;
		DateTime created;
		RunningDemo demo = await Program.StartAsync(Arguments(connectionString), cancellationToken: TestContext.Current.CancellationToken);
		await using (demo.ConfigureAwait(true))
		{
			using DemoHubDriver orders = new(demo, DemoHubs.ORDERS);
			using DemoHubDriver support = new(demo, DemoHubs.SUPPORT);
			using DemoHubDriver platform = new(demo, DemoHubs.PLATFORM);

			await orders.UntilStageAsync(DemoSeeder.WAITING_ORDER, "shipping");
			await orders.ChildrenAsync(DemoSeeder.WAITING_ORDER, 2);
			await orders.UntilStatusAsync(DemoSeeder.CANCELLED_ORDER, WorkflowStatus.Completed);
			await orders.UntilStageAsync(DemoSeeder.RETURN_TO_APPROVE, "waiting for approval");
			await support.UntilStageAsync(DemoSeeder.OPEN_TICKET, "Acknowledged");
			await support.UntilStatusAsync(DemoSeeder.ONBOARDED_CUSTOMER, WorkflowStatus.Completed);
			await support.ChildrenAsync(DemoSeeder.ONBOARDED_CUSTOMER, 1);
			await platform.UntilStageAsync(DemoSeeder.RECONCILIATION, "waiting for the next night");
			await platform.UntilStatusAsync(DemoSeeder.FAILED_IMPORT, WorkflowStatus.Failed);

			first = await EverythingAsync(demo);
			created = await ScheduleCreatedAtAsync(demo);
		}

		RunningDemo again = await Program.StartAsync(Arguments(connectionString), cancellationToken: TestContext.Current.CancellationToken);
		await using (again.ConfigureAwait(true))
		{
			Assert.Equal(first, await EverythingAsync(again));
			Assert.Equal(created, await ScheduleCreatedAtAsync(again));
		}

		// Seven seeded ones, the two parcels of the waiting order, the parcel of the cancelled one and the welcome.
		Assert.Equal(11, first.Count);
	}

	private static string[] Arguments(string connectionString)
		=> DemoFixture.Arguments($"--{DemoOptions.CONNECTION_STRING_KEY}={connectionString}", "--Demo:Seed=true");

	// Every execution of every hub, the hidden ones included.
	private static async Task<List<string>> EverythingAsync(RunningDemo demo)
	{
		List<string> all = [];
		foreach (string hub in DemoHubs.All)
		{
			using DemoHubDriver driver = new(demo, hub);
			using ApiResponse<WorkflowPageResponse> page = await driver.Api
				.ListWorkflowsAsync(hub, pageSize: 100, includeHidden: true, cancellationToken: TestContext.Current.CancellationToken)
				.ConfigureAwait(false);

			all.AddRange(page.Content!.Instances.Select(instance => $"{hub}/{instance.InstanceId}/{instance.ExecutionId}"));
		}

		all.Sort(StringComparer.Ordinal);
		return all;
	}

	// The one seeded schedule: a second start must find it, not replace it.
	private static async Task<DateTime> ScheduleCreatedAtAsync(RunningDemo demo)
	{
		IWorkflowScheduleClient schedules = demo.Api.Services.GetRequiredKeyedService<IWorkflowScheduleClient>(DemoHubs.PLATFORM);
		WorkflowSchedule? schedule = await schedules.GetScheduleAsync(DemoSeeder.RECONCILIATION_SCHEDULE, TestContext.Current.CancellationToken).ConfigureAwait(false);
		return schedule!.CreatedAt;
	}

	private async Task<string> CreateDatabaseAsync()
	{
		string server = fixture.Demo.Api.Services.GetRequiredService<DemoDatabase>().ConnectionString;
		string name = $"demo_{Guid.NewGuid():N}";
		await ExecuteAsync(server, $"CREATE DATABASE {name}").ConfigureAwait(false);

		return new NpgsqlConnectionStringBuilder(server) { Database = name }.ConnectionString;
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The statements are written in this class.")]
	private static async Task ExecuteAsync(string connectionString, string sql)
	{
		NpgsqlConnection connection = new(connectionString);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			NpgsqlCommand command = new(sql, connection);
			await using (command.ConfigureAwait(false))
			{
				await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			}
		}
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The statements are written in this class.")]
	private static async Task<object?> ScalarAsync(string connectionString, string sql)
	{
		NpgsqlConnection connection = new(connectionString);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			NpgsqlCommand command = new(sql, connection);
			await using (command.ConfigureAwait(false))
			{
				return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			}
		}
	}
}
