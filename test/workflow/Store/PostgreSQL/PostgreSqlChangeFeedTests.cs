// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves, against a real database, what the change feed's own tests cannot reach from the conformance kit: the C# and
/// the SQL halves of its wire format agree for every hub name and every id, a payload at its largest still goes through
/// <c>PG_NOTIFY</c>, a notification nobody can read becomes a resync, and a worker's channel is not the feed's.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every executed text is a fixed statement; names and payloads are bind parameters.")]
public sealed class PostgreSqlChangeFeedTests(PostgreSqlContainerFixture fixture)
{
	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(30);

	[Theory]
	[InlineData("orders")]
	[InlineData("héllo hub")]
	[InlineData("a hub with \"quotes\", 'apostrophes' and a \\ backslash")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ChannelName_InCSharp_EqualsWhatTheDatabaseComputes_AndIsNotAWorkChannel(string hubName)
	{
		(string change, string workflow, string entity) = await ReadChannelsAsync(hubName);

		Assert.Equal(ChangeNotifications.ComputeChannelName(hubName), change);
		Assert.NotEqual(workflow, change);
		Assert.NotEqual(entity, change);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ChannelName_ForTheLongestHubName_EqualsWhatTheDatabaseComputes()
	{
		string hubName = new('é', 255);

		(string change, _, _) = await ReadChannelsAsync(hubName);

		Assert.Equal(ChangeNotifications.ComputeChannelName(hubName), change);
	}

	[Theory]
	[InlineData("order-17", "9f1c")]
	[InlineData("@entity@a\"b\\c\té", "x\ny")]
	[InlineData("snow ☃ and 😀", "😀")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Payload_FromTheDatabase_IsReadBackExactlyByTheStore(string instanceId, string executionId)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT WORKFLOW.FN_CHANGE_PAYLOAD(@P_INSTANCE_ID, @P_EXECUTION_ID, 'StepCompleted')");
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("P_INSTANCE_ID", instanceId);
			command.Parameters.AddWithValue("P_EXECUTION_ID", executionId);
			string payload = (string)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;

			Assert.Equal(
				new WorkflowChange { InstanceId = instanceId, ExecutionId = executionId, Kind = WorkflowChangeKind.StepCompleted },
				ChangeNotifications.TryParse(payload));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Payload_AtItsLargest_StillGoesThroughNotify()
	{
		// 255 characters each, every one a control character that JSON writes as six bytes: the worst case the column
		// widths allow. A payload of 8000 bytes or more makes PG_NOTIFY raise, which would roll the signalling transaction back.
		string worst = new('\u0001', 255);
		string payload = await ReadPayloadAsync(worst, worst, "ApprovalResolved");

		Assert.InRange(Encoding.UTF8.GetByteCount(payload), 1, 7999);
		await NotifyAsync(ChangeNotifications.ComputeChannelName($"largest-{Guid.NewGuid():N}"), payload);
		Assert.Equal(
			new WorkflowChange { InstanceId = worst, ExecutionId = worst, Kind = WorkflowChangeKind.ApprovalResolved },
			ChangeNotifications.TryParse(payload));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Payload_ForIdsLongerThanAnyColumn_IsCutToTheirWidth_AndStillGoesThroughNotify()
	{
		// PostgreSQL does not enforce a function parameter's length, and a checkpoint that publishes no state names an
		// execution no column ever held: nothing but the function itself keeps the payload under PG_NOTIFY's limit.
		string tooLong = new('x', 100_000);
		string payload = await ReadPayloadAsync(tooLong, tooLong, "Checkpointed");

		Assert.InRange(Encoding.UTF8.GetByteCount(payload), 1, 7999);
		await NotifyAsync(ChangeNotifications.ComputeChannelName($"toolong-{Guid.NewGuid():N}"), payload);
		Assert.Equal(
			new WorkflowChange { InstanceId = new string('x', 255), ExecutionId = new string('x', 255), Kind = WorkflowChangeKind.Checkpointed },
			ChangeNotifications.TryParse(payload));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Watch_ANotificationNobodyCanRead_BecomesResyncRequired()
	{
		string hubName = $"changefeed-garbage-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = CreateStore(hubName);
		await using (store.ConfigureAwait(false))
		{
			IAsyncEnumerator<WorkflowChange> watch = ((IWorkflowChangeFeed)store).WatchAsync(new WorkflowChangeFilter { InstanceId = "a" }, TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
			await using (watch.ConfigureAwait(false))
			{
				Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch)).Kind);

				await NotifyAsync(ChangeNotifications.ComputeChannelName(hubName), "this is not a change");

				Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch)).Kind);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Watch_ANotificationOnAWorkChannel_IsNotAChange()
	{
		string hubName = $"changefeed-workchannel-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStore store = CreateStore(hubName);
		await using (store.ConfigureAwait(false))
		{
			IAsyncEnumerator<WorkflowChange> watch = ((IWorkflowChangeFeed)store).WatchAsync(new WorkflowChangeFilter(), TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
			await using (watch.ConfigureAwait(false))
			{
				Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch)).Kind);

				// What wakes a worker is not a change, and would have come first: a resync, if it were read as garbage.
				(_, string workflowChannel, string entityChannel) = await ReadChannelsAsync(hubName);
				await NotifyAsync(workflowChannel, "an-instance");
				await NotifyAsync(entityChannel, "@entity@key");
				string payload = await ReadPayloadAsync("a", "e", "Created");
				await NotifyAsync(ChangeNotifications.ComputeChannelName(hubName), payload);

				Assert.Equal(new WorkflowChange { InstanceId = "a", ExecutionId = "e", Kind = WorkflowChangeKind.Created }, await NextAsync(watch));
			}
		}
	}

	private PostgreSqlWorkflowStore CreateStore(string hubName)
		=> new(fixture.DataSource, Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = hubName, EnableListenNotify = false }), NullLogger<PostgreSqlWorkflowStore>.Instance);

	private async Task<(string Change, string Workflow, string Entity)> ReadChannelsAsync(string hubName)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT WORKFLOW.FN_CHANGE_CHANNEL(@P_HUB), WORKFLOW.FN_NOTIFY_CHANNEL(@P_HUB, FALSE), WORKFLOW.FN_NOTIFY_CHANNEL(@P_HUB, TRUE)");
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("P_HUB", hubName);
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				Assert.True(await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
				return (reader.GetString(0), reader.GetString(1), reader.GetString(2));
			}
		}
	}

	private async Task<string> ReadPayloadAsync(string instanceId, string executionId, string kind)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT WORKFLOW.FN_CHANGE_PAYLOAD(@P_INSTANCE_ID, @P_EXECUTION_ID, @P_KIND)");
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("P_INSTANCE_ID", instanceId);
			command.Parameters.AddWithValue("P_EXECUTION_ID", executionId);
			command.Parameters.AddWithValue("P_KIND", kind);
			return (string)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		}
	}

	private async Task NotifyAsync(string channel, string payload)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT PG_NOTIFY(@P_CHANNEL, @P_PAYLOAD)");
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("P_CHANNEL", channel);
			command.Parameters.AddWithValue("P_PAYLOAD", payload);
			_ = await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task<WorkflowChange> NextAsync(IAsyncEnumerator<WorkflowChange> watch)
	{
		Assert.True(await watch.MoveNextAsync().AsTask().WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(false));
		return watch.Current;
	}
}
