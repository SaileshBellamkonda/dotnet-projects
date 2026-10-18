// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Refit;

namespace GoldBull.Workflow.Api.Integration;

/// <summary>
/// Proves against a real PostgreSQL database that the admin plane runs one maintenance round at a time.
/// </summary>
/// <param name="fixture">The shared real PostgreSQL container, injected by xUnit.</param>
[Collection(nameof(RoundTripPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class MaintenanceRoundTripTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASecondRound_WhileOneIsRunning_IsAConflict()
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		deadline.CancelAfter(TimeSpan.FromMinutes(1));
		CancellationToken ct = deadline.Token;
		string taskHub = $"maintenance-{Guid.NewGuid():N}";
		using WorkflowApiFactory factory = new(new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["WorkflowApi:Authentication:DisableAuthorization"] = "true",
			["WorkflowApi:EnableAdmin"] = "true",
			[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = fixture.ConnectionString,
		});
		using HttpClient http = factory.CreateClient();
		IWorkflowAdminApiClient client = WorkflowApiClientFactory.CreateAdmin(http);

		NpgsqlConnection blocker = await fixture.DataSource.OpenConnectionAsync(ct).ConfigureAwait(true);
		await using (blocker.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await blocker.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (transaction.ConfigureAwait(true))
			{
				// A round locks rows of INSTANCES early on, so holding the whole table keeps the first one running.
				NpgsqlCommand block = new("LOCK TABLE WORKFLOW.INSTANCES IN ACCESS EXCLUSIVE MODE", blocker, transaction);
				await using (block.ConfigureAwait(true))
				{
					_ = await block.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				Task<ApiResponse<string>> first = client.RunMaintenanceAsync(taskHub, ct);
				await WaitForTheRoundToTakeItsLockAsync(ct).ConfigureAwait(true);

				ApiResponse<string> second = await client.RunMaintenanceAsync(taskHub, ct).ConfigureAwait(true);
				await transaction.RollbackAsync(ct).ConfigureAwait(true);
				ApiResponse<string> completed = await first.ConfigureAwait(true);

				Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
				Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
			}
		}
	}

	/// <summary>Waits until a session of this database holds an advisory lock, which only a maintenance round takes here.</summary>
	private async Task WaitForTheRoundToTakeItsLockAsync(CancellationToken cancellationToken)
	{
		NpgsqlCommand held = fixture.DataSource.CreateCommand(
			"""
			SELECT EXISTS (
				SELECT 1 FROM pg_locks
				WHERE locktype = 'advisory' AND granted
					AND database = (SELECT oid FROM pg_database WHERE datname = current_database()))
			""");
		await using (held.ConfigureAwait(true))
		{
			while (await held.ExecuteScalarAsync(cancellationToken).ConfigureAwait(true) is not true)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(true);
			}
		}
	}
}
