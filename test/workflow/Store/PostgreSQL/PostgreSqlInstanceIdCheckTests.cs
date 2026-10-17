// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves that the schema refuses the portable part of the instance id rule on every table that holds an instance id:
/// the instance itself, the target of a message and the instance an approval asks for.
/// </summary>
/// <remarks>
/// The database check is a backstop for a write that skipped the code (<see cref="InstanceIdRule"/> is the full rule), so it
/// holds only what a PostgreSQL regular expression can say portably: no <c>/</c>, <c>\</c>, <c>%</c>, <c>.</c> and no control
/// character. A refused id answers SQLSTATE <c>23514</c>. A message to a bad target would otherwise be accepted and then
/// fail the claim's instance insert on every retry, so the messages table carries the check too.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed class PostgreSqlInstanceIdCheckTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private const string CHECK_VIOLATION = "23514";

	private PostgreSqlWorkflowStore _store = null!;

	private IWorkflowStore Store => _store;

	/// <summary>The endings that must be refused, appended to a probe id that is unique per run; the database is shared.</summary>
	public static TheoryData<string> RefusedEndings => new()
	{
		"/b",
		"\\b",
		"%b",
		".b",
		".",
		"\tb",
		"\u0085b",
		"\u007Fb",
	};

	/// <summary>The ids the schema lets through: ordinary ones, a letter beyond ASCII and the separators of an entity id.</summary>
	public static TheoryData<string> AcceptedEndings => new()
	{
		"a:b_c-d@e",
		"é",
	};

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = $"idcheck-{Guid.NewGuid():N}",
			EnableListenNotify = false,
		};

		_store = new PostgreSqlWorkflowStore(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await _store.CreateIfNotExistsAsync().ConfigureAwait(false);
		await _store.StartAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _store.StopAsync(isForced: true).ConfigureAwait(false);
		await _store.DeleteAsync().ConfigureAwait(false);
		await _store.DisposeAsync().ConfigureAwait(false);
		GC.SuppressFinalize(this);
	}

	[Theory]
	[MemberData(nameof(RefusedEndings))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Instance_WithAnIdBreakingThePortableRule_IsRefused(string ending)
	{
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => CreateInstanceAsync(ProbeId(ending))).ConfigureAwait(true);

		Assert.Equal(CHECK_VIOLATION, SqlStateOf(failure));
	}

	[Theory]
	[MemberData(nameof(AcceptedEndings))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Instance_WithAnOrdinaryId_IsAccepted(string ending)
	{
		string instanceId = ProbeId(ending);

		await CreateInstanceAsync(instanceId).ConfigureAwait(true);

		Assert.NotNull(await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Theory]
	[MemberData(nameof(RefusedEndings))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Message_ToATargetBreakingThePortableRule_IsRefused(string ending)
	{
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => SendAsync(ProbeId(ending))).ConfigureAwait(true);

		Assert.Equal(CHECK_VIOLATION, SqlStateOf(failure));
	}

	[Theory]
	[MemberData(nameof(AcceptedEndings))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Message_ToAnOrdinaryTarget_IsAccepted(string ending)
	{
		await SendAsync(ProbeId(ending)).ConfigureAwait(true);

		Assert.Equal(1L, await CountMessagesAsync().ConfigureAwait(true));
	}

	[Theory]
	[MemberData(nameof(RefusedEndings))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Approval_ForAnIdBreakingThePortableRule_IsRefused(string ending)
	{
		PostgresException failure = await Assert.ThrowsAsync<PostgresException>(() => InsertApprovalAsync(ProbeId(ending))).ConfigureAwait(true);

		Assert.Equal(CHECK_VIOLATION, failure.SqlState);
		Assert.Equal("chk_approvals_instance_id", failure.ConstraintName);
	}

	[Theory]
	[MemberData(nameof(AcceptedEndings))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Approval_ForAnOrdinaryId_IsAccepted(string ending)
	{
		await InsertApprovalAsync(ProbeId(ending)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryTable_NamesItsConstraint_AndTheMessagesOneIsCommented()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		NpgsqlCommand command = fixture.DataSource.CreateCommand("""
			SELECT conrelid::regclass::text || '.' || conname::text || ':' || (obj_description(oid, 'pg_constraint') IS NOT NULL)::text
			FROM pg_constraint
			WHERE conname IN ('chk_instances_instance_id', 'chk_messages_target_instance_id', 'chk_approvals_instance_id')
				AND pg_get_constraintdef(oid) LIKE '%!~%'
			ORDER BY 1
			""");
		await using (command.ConfigureAwait(true))
		{
			List<string> rows = [];
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(true);
			await using (reader.ConfigureAwait(true))
			{
				while (await reader.ReadAsync(ct).ConfigureAwait(true))
				{
					rows.Add(reader.GetString(0));
				}
			}

			Assert.Equal(
				[
					"workflow.approvals.chk_approvals_instance_id:true",
					"workflow.instances.chk_instances_instance_id:true",
					"workflow.messages.chk_messages_target_instance_id:true",
				],
				rows);
		}
	}

	private static string ProbeId(string ending) => $"probe-{Guid.NewGuid():N}{ending}";

	private static string? SqlStateOf(Exception failure)
	{
		for (Exception? current = failure; current is not null; current = current.InnerException)
		{
			if (current is PostgresException postgres)
			{
				return postgres.SqlState;
			}
		}

		return null;
	}

	private Task CreateInstanceAsync(string instanceId)
		=> Store.CreateWorkflowAsync(
			new CreateWorkflowRequest
			{
				InstanceId = instanceId,
				ExecutionId = Guid.NewGuid().ToString("N"),
				ExecutionCreatedAt = DateTime.UtcNow,
				Name = "InstanceIdCheckTestWorkflow",
				Version = "1.0",
				StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
				DedupeStatuses = [],
			},
			TestContext.Current.CancellationToken);

	private Task SendAsync(string targetInstanceId)
		=> Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = targetInstanceId, Payload = """{"eventType":"EventRaised"}""" }],
			TestContext.Current.CancellationToken);

	private async Task InsertApprovalAsync(string instanceId)
	{
		NpgsqlCommand insert = fixture.DataSource.CreateCommand("""
			INSERT INTO workflow.approvals (hub, approval_id, instance_id, execution_id, task_scheduled_id, group_name, description, requested_at, expires_at)
			VALUES (@hub, @approval_id, @instance_id, @execution_id, 0, 'ops', 'probe', CURRENT_TIMESTAMP, CURRENT_TIMESTAMP + INTERVAL '1 hour')
			""");
		await using (insert.ConfigureAwait(false))
		{
			insert.Parameters.AddWithValue("hub", _store.HubName);
			insert.Parameters.AddWithValue("approval_id", Guid.NewGuid().ToString("N"));
			insert.Parameters.AddWithValue("instance_id", instanceId);
			insert.Parameters.AddWithValue("execution_id", Guid.NewGuid().ToString("N"));
			_ = await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<long> CountMessagesAsync()
	{
		NpgsqlCommand count = fixture.DataSource.CreateCommand("SELECT count(*) FROM workflow.messages WHERE hub = @hub");
		await using (count.ConfigureAwait(false))
		{
			count.Parameters.AddWithValue("hub", _store.HubName);
			return (long)(await count.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		}
	}
}
