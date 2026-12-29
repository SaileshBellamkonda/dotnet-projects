// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.Workflow.Engine;

/// <summary>Proves the create request and start message of a start, which the client and every other starter of a workflow share.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowStartRequestFactoryTests
{
	private static readonly DateTime _now = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

	// The expected values are the ones a start through the client has always written, so this holds for the client whatever builds its request.
	[Fact]
	public async Task StartThroughTheClient_SendsTheRequestAndStartMessage()
	{
		const string SOURCE = "GoldBull.Workflow.Tests.StartRequest";
		string? traceParent = null;
		using ActivitySource source = new(SOURCE);
		using ActivityListener listener = new()
		{
			ShouldListenTo = candidate => candidate.Name == SOURCE,
			Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStarted = activity => traceParent = activity.Id,
		};
		ActivitySource.AddActivityListener(listener);
		IWorkflowStore store = DispatchProxy.Create<IWorkflowStore, CapturingStore>();
		WorkflowClient client = new(store) { TimeProvider = new FixedTimeProvider(_now), ActivitySource = source };
		StartWorkflowOptions options = Options();

		using Activity parent = new("parent");
		parent.TraceStateString = "vendor=state";
		_ = parent.Start();
		WorkflowInstanceId instance = await client.StartWorkflowAsync("order-7", "Order", "V2", new { Id = 7 }, options, TestContext.Current.CancellationToken);

		Assert.NotNull(traceParent);
		AssertRequest(Expected(instance.ExecutionId!, options, """{"id":7}""", traceParent, "vendor=state"), ((CapturingStore)store).Request);
	}

	[Fact]
	public void Create_WithOptions_CarriesThemIntoTheRequestAndTheStartMessage()
	{
		StartWorkflowOptions options = Options();
		const string TRACE_PARENT = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

		CreateWorkflowRequest request = WorkflowStartRequestFactory.Create(
			new() { InstanceId = "order-7", ExecutionId = "run-1" }, "Order", "V2", """{"Id":7}""", options, _now, TRACE_PARENT, "vendor=state");

		AssertRequest(Expected("run-1", options, """{"Id":7}""", TRACE_PARENT, "vendor=state"), request);
	}

	[Fact]
	public void Create_WithoutOptions_PermitsNoReuseAndHidesNothing()
	{
		CreateWorkflowRequest request = WorkflowStartRequestFactory.Create(
			new() { InstanceId = "order-7", ExecutionId = "run-1" }, "Order", version: null, serializedInput: null, options: null, _now, traceParent: null, traceState: null);

		Assert.Equal(string.Empty, request.Version);
		Assert.Null(request.Tags);
		Assert.Null(request.ScheduledStartTime);
		Assert.False(request.IsHidden);
		Assert.Empty(request.DedupeStatuses);
		ExecutionStartedRecord started = Started(request);
		Assert.Null(started.Version);
		Assert.Null(started.Input);
		Assert.Null(started.Deadline);
		Assert.Null(started.TraceParent);
	}

	// A caller that holds stored input passes the text, which must not be serialized again into a JSON string.
	[Fact]
	public void Create_PutsTheSerializedInputInTheStartMessageAsGiven()
	{
		const string INPUT = """ { "kept" : "as written" } """;

		CreateWorkflowRequest request = WorkflowStartRequestFactory.Create(
			new() { InstanceId = "order-7", ExecutionId = "run-1" }, "Order", "V2", INPUT, options: null, _now, traceParent: null, traceState: null);

		Assert.Equal(INPUT, Started(request).Input);
	}

	private static StartWorkflowOptions Options() => new()
	{
		Tags = new Dictionary<string, string> { ["team"] = "ops" },
		StartAt = _now.AddHours(1),
		Deadline = _now.AddHours(2),
		IsHidden = true,
		ReuseIfStatus = WorkflowStatus.Failed,
	};

	private static CreateWorkflowRequest Expected(string executionId, StartWorkflowOptions options, string input, string traceParent, string traceState)
	{
		WorkflowInstanceId instance = new() { InstanceId = "order-7", ExecutionId = executionId };
		ExecutionStartedRecord started = new()
		{
			EventId = -1,
			Name = "Order",
			Version = "V2",
			Input = input,
			Instance = instance,
			Timestamp = _now,
			Tags = options.Tags,
			ScheduledStartTime = options.StartAt,
			Deadline = options.Deadline,
			IsHidden = true,
			TraceParent = traceParent,
			TraceState = traceState,
		};

		return new CreateWorkflowRequest
		{
			InstanceId = "order-7",
			ExecutionId = executionId,
			ExecutionCreatedAt = _now,
			Name = "Order",
			Version = "V2",
			StartMessagePayload = JsonPayloadSerializer.Default.Serialize(new WorkflowMessage { Event = started, Instance = instance })!,
			Tags = options.Tags,
			ScheduledStartTime = options.StartAt,
			IsHidden = true,
			DedupeStatuses = [WorkflowStatus.Failed],
		};
	}

	private static void AssertRequest(CreateWorkflowRequest expected, CreateWorkflowRequest? actual)
	{
		Assert.NotNull(actual);
		Assert.Equal(expected.StartMessagePayload, actual.StartMessagePayload);
		Assert.Equivalent(expected, actual, strict: true);
	}

	private static ExecutionStartedRecord Started(CreateWorkflowRequest request) =>
		Assert.IsType<ExecutionStartedRecord>(
			((WorkflowMessage)JsonPayloadSerializer.Default.Deserialize(request.StartMessagePayload, typeof(WorkflowMessage))!).Event);

	private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}

	// A store that keeps the create request and refuses every other call. Not sealed, since the proxy derives from it.
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy derives from this type at run time.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy creates a derived type at run time.")]
	private class CapturingStore : DispatchProxy
	{
		public CreateWorkflowRequest? Request { get; private set; }

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
		{
			if (targetMethod?.Name != nameof(IWorkflowStore.CreateWorkflowAsync))
			{
				throw new NotSupportedException(targetMethod?.Name);
			}

			Request = (CreateWorkflowRequest)args![0]!;
			return Task.CompletedTask;
		}
	}
}
