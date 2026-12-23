// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that the live events stream of an instance opens and goes on only for an execution the caller may see.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: a hidden instance answers as a missing one before anything is
/// written; the id of an execution is checked once, and again when a signal names another execution or a resync arrives,
/// since a new execution may carry another name under the same instance id; a signal of an execution that is not allowed
/// is never written and ends the stream. Every read of a stream here is bounded, so a test that fails cannot hang.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowNameEventStreamTests
{
	private const string ROUTE = "default/workflows/order-42/events";
	private const string RESYNC_FRAME = "event: resync\ndata: {}";

	private static WorkflowSnapshot Snapshot(string name, string executionId = "e-1")
		=> RunFixtures.Snapshot(WorkflowStatus.Running, executionId: executionId) with { Name = name };

	private static WorkflowChange Change(string executionId, WorkflowChangeKind kind = WorkflowChangeKind.Checkpointed)
		=> new() { InstanceId = RunFixtures.INSTANCE_ID, ExecutionId = executionId, Kind = kind };

	private static FakeChangeFeedWorkflowStore Store(string name)
		=> new()
		{
			Snapshot = Snapshot(name),
			SnapshotsByExecutionId = new Dictionary<string, WorkflowSnapshot> { ["e-1"] = Snapshot(name) },
		};

	/// <summary>Reads until the stream ends, which fails the test when it does not within the wait.</summary>
	private static async Task<List<string>> ReadToEndAsync(EventStream stream)
	{
		List<string> frames = [];
		while (await stream.NextFrameOrEndAsync().WaitAsync(EventStream.Wait, TestContext.Current.CancellationToken).ConfigureAwait(true) is { } frame)
		{
			frames.Add(frame);
		}

		return frames;
	}

	[Fact]
	public async Task RestrictedCaller_AllowedInstance_OpensAndStreams_WithoutReadingStateForEachSignal()
	{
		FakeChangeFeedWorkflowStore store = Store("Order");
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Ord*"));

		using EventStream stream = await host.OpenStreamAsync(ROUTE, WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, stream.Response.StatusCode);
		Assert.Equal(RESYNC_FRAME, await stream.NextFrameAsync().ConfigureAwait(true));

		// The resync was checked: one read at opening, one for the resync.
		Assert.Equal(2, store.StateReads);

		store.Emit(Change("e-1"));
		store.Emit(Change("e-1", WorkflowChangeKind.StepClaimed));
		Assert.Contains("\"executionId\":\"e-1\"", await stream.NextFrameAsync().ConfigureAwait(true), StringComparison.Ordinal);
		Assert.Contains("StepClaimed", await stream.NextFrameAsync().ConfigureAwait(true), StringComparison.Ordinal);
		Assert.Equal(2, store.StateReads);
	}

	[Fact]
	public async Task RestrictedCaller_ExecutionReusedUnderAnotherName_EndsTheStream_AndTheNewDataNeverArrives()
	{
		FakeChangeFeedWorkflowStore store = Store("Order");
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order"));
		using EventStream stream = await host.OpenStreamAsync(ROUTE, WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);
		Assert.Equal(RESYNC_FRAME, await stream.NextFrameAsync().ConfigureAwait(true));

		store.SnapshotsByExecutionId = new Dictionary<string, WorkflowSnapshot>
		{
			["e-1"] = Snapshot("Order"),
			["e-2"] = Snapshot("Secret", "e-2"),
		};
		store.Emit(Change("e-2", WorkflowChangeKind.Created));
		store.Emit(Change("e-2"));

		List<string> rest = await ReadToEndAsync(stream).ConfigureAwait(true);

		Assert.DoesNotContain(rest, static frame => frame.Contains("e-2", StringComparison.Ordinal));
	}

	[Fact]
	public async Task RestrictedCaller_NewExecutionOfAnAllowedName_IsStreamed_AndCheckedOnce()
	{
		FakeChangeFeedWorkflowStore store = Store("Order");
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order"));
		using EventStream stream = await host.OpenStreamAsync(ROUTE, WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);
		_ = await stream.NextFrameAsync().ConfigureAwait(true);
		int before = store.StateReads;
		store.SnapshotsByExecutionId = new Dictionary<string, WorkflowSnapshot> { ["e-2"] = Snapshot("Order", "e-2") };

		store.Emit(Change("e-2", WorkflowChangeKind.Created));
		store.Emit(Change("e-2"));

		Assert.Contains("\"executionId\":\"e-2\"", await stream.NextFrameAsync().ConfigureAwait(true), StringComparison.Ordinal);
		Assert.Contains("\"executionId\":\"e-2\"", await stream.NextFrameAsync().ConfigureAwait(true), StringComparison.Ordinal);
		Assert.Equal(before + 1, store.StateReads);
	}

	[Fact]
	public async Task RestrictedCaller_ResyncAfterTheInstanceBecameHidden_EndsTheStream()
	{
		FakeChangeFeedWorkflowStore store = Store("Order");
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order"));
		using EventStream stream = await host.OpenStreamAsync(ROUTE, WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);
		_ = await stream.NextFrameAsync().ConfigureAwait(true);

		store.Snapshot = Snapshot("Secret", "e-2");
		store.Emit(WorkflowChange.Resync);

		Assert.Empty(await ReadToEndAsync(stream).ConfigureAwait(true));
	}

	[Fact]
	public async Task RestrictedCaller_HiddenInstance_IsAnsweredAsAMissingOne_AndNothingIsStreamed()
	{
		FakeChangeFeedWorkflowStore hidden = Store("Order");
		FakeChangeFeedWorkflowStore missing = new() { Snapshot = null };
		using WorkflowNameTestHost hiddenHost = new(hidden, new FakeWorkflowNameAuthorizer("Pay*"));
		using WorkflowNameTestHost missingHost = new(missing, new FakeWorkflowNameAuthorizer("Pay*"));

		using EventStream hiddenStream = await hiddenHost.OpenStreamAsync(ROUTE, WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);
		using EventStream missingStream = await missingHost.OpenStreamAsync(ROUTE, WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, missingStream.Response.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, hiddenStream.Response.StatusCode);
		Assert.NotEqual("text/event-stream", hiddenStream.Response.Content.Headers.ContentType?.MediaType);
		Assert.Empty(hidden.Filters);
	}

	[Fact]
	public async Task RestrictedCaller_EmptyList_HidesTheInstance()
	{
		FakeChangeFeedWorkflowStore store = Store("Order");
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer());

		using EventStream stream = await host.OpenStreamAsync(ROUTE, WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, stream.Response.StatusCode);
		Assert.Empty(store.Filters);
	}

	[Fact]
	public async Task UnrestrictedCaller_StreamsAsBefore_WithOneStateReadAtOpening()
	{
		FakeChangeFeedWorkflowStore store = Store("Anything");
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		using EventStream stream = await host.OpenStreamAsync(ROUTE, WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);
		Assert.Equal(RESYNC_FRAME, await stream.NextFrameAsync().ConfigureAwait(true));
		store.Emit(Change("e-9", WorkflowChangeKind.Created));
		Assert.Contains("e-9", await stream.NextFrameAsync().ConfigureAwait(true), StringComparison.Ordinal);
		store.Emit(WorkflowChange.Resync);
		Assert.Equal(RESYNC_FRAME, await stream.NextFrameAsync().ConfigureAwait(true));

		Assert.Equal(1, store.StateReads);
	}
}
