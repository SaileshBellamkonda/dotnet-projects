// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Exercises <see cref="IWorkflowLogStore"/>: entries read back in the order appended and from a cursor, filtered by
/// task id and level, kept within both limits, and gone once the instance is purged. Skipped for a store without the
/// facet.
/// </summary>
public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>Entries read back in the order appended, over several appends, and a cursor continues after what was read.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetLogsAsync_ReturnsEntriesInTheOrderAppended_AndContinuesFromACursor()
	{
		IWorkflowLogStore logs = RequireLogStore();
		(string instanceId, string executionId, _) = await CreateInstanceAsync().ConfigureAwait(false);

		await AppendAsync(logs, instanceId, executionId, [LogEntry("one"), LogEntry("two")]).ConfigureAwait(false);
		await AppendAsync(logs, instanceId, executionId, [LogEntry("three")]).ConfigureAwait(false);

		IReadOnlyList<WorkflowLogEntry> all = await ReadLogsAsync(logs, instanceId, executionId).ConfigureAwait(false);
		Assert.Equal(["one", "two", "three"], all.Select(entry => entry.Message));
		Assert.True(all[0].SequenceNumber < all[1].SequenceNumber && all[1].SequenceNumber < all[2].SequenceNumber);

		IReadOnlyList<WorkflowLogEntry> page = await ReadLogsAsync(logs, instanceId, executionId, query => query with { PageSize = 2 }).ConfigureAwait(false);
		Assert.Equal(["one", "two"], page.Select(entry => entry.Message));

		IReadOnlyList<WorkflowLogEntry> rest = await ReadLogsAsync(logs, instanceId, executionId, query => query with { AfterSequence = page[^1].SequenceNumber }).ConfigureAwait(false);
		Assert.Equal("three", Assert.Single(rest).Message);
		Assert.Empty(await ReadLogsAsync(logs, instanceId, executionId, query => query with { AfterSequence = rest[0].SequenceNumber }).ConfigureAwait(false));
	}

	/// <summary>Every field of an entry reads back as written.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetLogsAsync_ReturnsEveryFieldAsWritten()
	{
		IWorkflowLogStore logs = RequireLogStore();
		(string instanceId, string executionId, _) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowLogEntry written = LogEntry("shipped café", WorkflowLogLevel.Error, taskId: 3) with
		{
			StepName = "Ship",
			EventId = 42,
			EventName = "ShipmentFailed",
			ExceptionText = "System.InvalidOperationException: no courier",
		};

		await AppendAsync(logs, instanceId, executionId, [written]).ConfigureAwait(false);

		WorkflowLogEntry read = Assert.Single(await ReadLogsAsync(logs, instanceId, executionId).ConfigureAwait(false));

		// A store keeps microseconds, so the timestamp is compared to the millisecond.
		Assert.Equal(written.Timestamp, read.Timestamp, TimeSpan.FromMilliseconds(1));
		Assert.Equal(written with { SequenceNumber = read.SequenceNumber, Timestamp = read.Timestamp }, read);
	}

	/// <summary>The task id and level filters narrow what is read, together as well as apart.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetLogsAsync_FiltersByTaskIdAndLevel()
	{
		IWorkflowLogStore logs = RequireLogStore();
		(string instanceId, string executionId, _) = await CreateInstanceAsync().ConfigureAwait(false);
		await AppendAsync(
			logs,
			instanceId,
			executionId,
			[
				LogEntry("workflow", WorkflowLogLevel.Warning),
				LogEntry("step 0 info", WorkflowLogLevel.Information, taskId: 0),
				LogEntry("step 0 error", WorkflowLogLevel.Error, taskId: 0),
				LogEntry("step 1 info", WorkflowLogLevel.Information, taskId: 1),
			]).ConfigureAwait(false);

		IReadOnlyList<WorkflowLogEntry> byTask = await ReadLogsAsync(logs, instanceId, executionId, query => query with { TaskId = 0 }).ConfigureAwait(false);
		Assert.Equal(["step 0 info", "step 0 error"], byTask.Select(entry => entry.Message));

		IReadOnlyList<WorkflowLogEntry> byLevel = await ReadLogsAsync(logs, instanceId, executionId, query => query with { MinimumLevel = WorkflowLogLevel.Warning }).ConfigureAwait(false);
		Assert.Equal(["workflow", "step 0 error"], byLevel.Select(entry => entry.Message));

		IReadOnlyList<WorkflowLogEntry> both = await ReadLogsAsync(logs, instanceId, executionId, query => query with { TaskId = 0, MinimumLevel = WorkflowLogLevel.Warning }).ConfigureAwait(false);
		Assert.Equal("step 0 error", Assert.Single(both).Message);
	}

	/// <summary>Purging an instance removes the logs it had.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_RemovesTheInstanceLogs()
	{
		IWorkflowLogStore logs = RequireLogStore();
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		await AppendAsync(logs, instanceId, executionId, [LogEntry("kept until purged")]).ConfigureAwait(false);

		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.CheckpointWorkflowAsync(
			BuildCheckpoint(
				instanceId, executionId, executionCreatedAt, claim.LockToken,
				consumedMessageIds: [.. claim.Messages.Select(message => message.MessageId)],
				status: WorkflowStatus.Completed),
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowPurgeResult result = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { InstanceIds = [instanceId], CreatedTimeFrom = executionCreatedAt.AddDays(-1), RuntimeStatus = [] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(1, result.DeletedInstanceCount);
		Assert.Empty(await ReadLogsAsync(logs, instanceId, executionId).ConfigureAwait(false));

		// A late append, as of a step still running when its instance was purged, brings nothing back.
		await AppendAsync(logs, instanceId, executionId, [LogEntry("too late")]).ConfigureAwait(false);
		Assert.Empty(await ReadLogsAsync(logs, instanceId, executionId).ConfigureAwait(false));
	}

	/// <summary>An execution keeps its limit of entries, one marker, and nothing after it.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AppendLogsAsync_BeyondTheEntryLimit_KeepsOneMarkerAndDropsTheRest()
	{
		IWorkflowLogStore logs = RequireLogStore();
		(string instanceId, string executionId, _) = await CreateInstanceAsync().ConfigureAwait(false);

		await AppendAsync(logs, instanceId, executionId, [LogEntry("one"), LogEntry("two")], maxEntries: 3).ConfigureAwait(false);
		await AppendAsync(logs, instanceId, executionId, [LogEntry("three")], maxEntries: 3).ConfigureAwait(false);

		// Filled to the limit and no further, so there is no marker yet.
		Assert.Equal(3, (await ReadLogsAsync(logs, instanceId, executionId).ConfigureAwait(false)).Count);

		await AppendAsync(logs, instanceId, executionId, [LogEntry("four"), LogEntry("five")], maxEntries: 3).ConfigureAwait(false);
		await AppendAsync(logs, instanceId, executionId, [LogEntry("six")], maxEntries: 3).ConfigureAwait(false);

		IReadOnlyList<WorkflowLogEntry> kept = await ReadLogsAsync(logs, instanceId, executionId).ConfigureAwait(false);
		Assert.Equal(4, kept.Count);
		Assert.Equal(["one", "two", "three"], kept.Take(3).Select(entry => entry.Message));
		Assert.Equal(WorkflowLogLimits.LIMIT_REACHED_EVENT_NAME, kept[^1].EventName);
		Assert.Equal(WorkflowLogLevel.Warning, kept[^1].Level);
	}

	/// <summary>An entry's message and exception text are cut to the size limit together, never through a character.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AppendLogsAsync_AnOversizedEntry_IsCutToTheLimit()
	{
		IWorkflowLogStore logs = RequireLogStore();
		(string instanceId, string executionId, _) = await CreateInstanceAsync().ConfigureAwait(false);

		// Two bytes each in UTF-8, so eleven bytes hold five of them and one byte of the exception.
		WorkflowLogEntry oversized = LogEntry(new string('é', 20)) with { ExceptionText = new string('x', 20) };
		await logs.AppendLogsAsync(
			new WorkflowLogAppendRequest { InstanceId = instanceId, ExecutionId = executionId, Entries = [oversized], MaxEntryBytes = 11 },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowLogEntry kept = Assert.Single(await ReadLogsAsync(logs, instanceId, executionId).ConfigureAwait(false));
		Assert.Equal(new string('é', 5), kept.Message);
		Assert.Equal("x", kept.ExceptionText);
	}

	/// <summary>An append for an execution that does not exist stores nothing and fails nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AppendLogsAsync_ForAnUnknownExecution_StoresNothing()
	{
		IWorkflowLogStore logs = RequireLogStore();
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);

		await AppendAsync(logs, instanceId, "no-such-execution", [LogEntry("nowhere")]).ConfigureAwait(false);

		Assert.Empty(await ReadLogsAsync(logs, instanceId, "no-such-execution").ConfigureAwait(false));
	}

	/// <summary>Gets the store's log facet, or skips the test for a store without one.</summary>
	private IWorkflowLogStore RequireLogStore()
	{
		Assert.SkipWhen(Store is not IWorkflowLogStore, "The store does not implement IWorkflowLogStore.");
		return (IWorkflowLogStore)Store;
	}

	/// <summary>Builds an entry with the fields a store requires.</summary>
	private static WorkflowLogEntry LogEntry(string message, WorkflowLogLevel level = WorkflowLogLevel.Information, int? taskId = null) => new()
	{
		Timestamp = DateTime.UtcNow,
		Level = level,
		Category = "Conformance",
		Message = message,
		TaskId = taskId,
	};

	/// <summary>Appends entries to one execution.</summary>
	private static Task AppendAsync(IWorkflowLogStore logs, string instanceId, string executionId, IReadOnlyList<WorkflowLogEntry> entries, int maxEntries = WorkflowLogLimits.DEFAULT_MAX_ENTRIES_PER_EXECUTION)
		=> logs.AppendLogsAsync(
			new WorkflowLogAppendRequest { InstanceId = instanceId, ExecutionId = executionId, Entries = entries, MaxEntriesPerExecution = maxEntries },
			TestContext.Current.CancellationToken);

	/// <summary>Reads one execution's log, which a store with the facet always can.</summary>
	private static async Task<IReadOnlyList<WorkflowLogEntry>> ReadLogsAsync(IWorkflowLogStore logs, string instanceId, string executionId, Func<WorkflowLogQuery, WorkflowLogQuery>? narrow = null)
	{
		WorkflowLogQuery query = new() { InstanceId = instanceId, ExecutionId = executionId };
		IReadOnlyList<WorkflowLogEntry>? entries = await logs.GetLogsAsync(narrow is null ? query : narrow(query), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(entries);
		return entries;
	}
}
