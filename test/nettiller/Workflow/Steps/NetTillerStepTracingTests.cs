// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests of the span that wraps a step: its name and attributes, its parent, and that it records how the step ended without recording anything a device sent.
/// </summary>
/// <remarks>
/// An <see cref="ActivityListener"/> is process-wide and the test classes run in parallel, so every test starts a parent span of its own and looks only at the spans of that trace.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerStepTracingTests : IDisposable
{
	private const string TEST_SOURCE_NAME = "GoldBull.Test.NetTillerStepTracing";

	private static readonly ActivitySource _testSource = new(TEST_SOURCE_NAME);

	private readonly ConcurrentBag<Activity> _stopped = [];

	private readonly ActivityListener _listener;

	/// <summary>
	/// Initializes a new instance of the <see cref="NetTillerStepTracingTests"/> class and starts listening to the NetTiller source and the test source.
	/// </summary>
	public NetTillerStepTracingTests()
	{
		_listener = new ActivityListener
		{
			ShouldListenTo = static source => source.Name is NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME or TEST_SOURCE_NAME,
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = _stopped.Add,
		};
		ActivitySource.AddActivityListener(_listener);
	}

	/// <inheritdoc/>
	public void Dispose() => _listener.Dispose();

	private static Activity StartParent(string? instanceId = "instance-1", string? executionId = "execution-1")
	{
		Activity parent = _testSource.StartActivity("step:Test") ?? throw new InvalidOperationException("The test listener did not sample the parent span.");
		_ = parent.SetTag(NetTillerStepTracing.ATTRIBUTE_INSTANCE_ID, instanceId);
		_ = parent.SetTag(NetTillerStepTracing.ATTRIBUTE_EXECUTION_ID, executionId);
		return parent;
	}

	private Activity[] SpansOf(Activity parent) => [.. _stopped.Where(span => span.TraceId == parent.TraceId && span.Source.Name == NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME)];

	/// <summary>
	/// Verifies, for every operation, that the step runs inside a span named for its operation, parented on the span that is current (the span of the step that the Workflow engine starts), with
	/// the name and version of the step, the operation, the bounded device type, and the instance and execution ids copied from the parent as attributes of the span.
	/// </summary>
	/// <param name="operation">The operation.</param>
	/// <param name="stepName">The step name from the contract.</param>
	/// <param name="stepVersion">The step version from the contract.</param>
	[Theory]
	[MemberData(nameof(Operations))]
	public async Task RunAsync_StartsASpanForTheOperationUnderTheCurrentSpan(string operation, string stepName, string stepVersion)
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		using Activity parent = StartParent();

		// Act
		await executor.RunAsync(operation, "cisco_ios", _ => Task.FromResult(1), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		parent.Stop();
		Activity span = Assert.Single(SpansOf(parent));
		Assert.Equal($"nettiller.step.{operation}", span.OperationName);
		Assert.Equal(ActivityKind.Internal, span.Kind);
		Assert.Equal(parent.SpanId, span.ParentSpanId);
		Assert.Equal(stepName, span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_STEP_NAME));
		Assert.Equal(stepVersion, span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_STEP_VERSION));
		Assert.Equal(operation, span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_OPERATION));
		Assert.Equal("cisco_ios", span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE));
		Assert.Equal("instance-1", span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_INSTANCE_ID));
		Assert.Equal("execution-1", span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_EXECUTION_ID));
		Assert.Equal(ActivityStatusCode.Unset, span.Status);
		Assert.Null(span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE));
	}

	/// <summary>Gets every operation with the name and version of its step.</summary>
	public static TheoryData<string, string, string> Operations => [.. NetTillerOperations.Catalog.Select(static info => (info.Operation, info.StepName, info.StepVersion))];

	/// <summary>
	/// Verifies that a failure ends the span with the error status and the bounded code, and records neither the message nor any text of the exception: the span of a
	/// failed attempt cannot carry what a device printed.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheOperationFails_EndsTheSpanWithTheCodeAndNothingElse()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		using Activity parent = StartParent();

		// Act
		_ = await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<int>(NetTillerOperations.COMMAND_SEND, "cisco_ios", _ => throw new DeviceAuthenticationException("the device said: Sup3r-Secret"), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		parent.Stop();
		Activity span = Assert.Single(SpansOf(parent));
		Assert.Equal(ActivityStatusCode.Error, span.Status);
		Assert.Null(span.StatusDescription);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE));
		Assert.All(span.TagObjects, tag => Assert.DoesNotContain("Sup3r-Secret", tag.Value?.ToString() ?? string.Empty, StringComparison.Ordinal));
		Assert.Empty(span.Events);
	}

	/// <summary>
	/// Verifies that a failure the operation raised itself (a refused request) and a failure that is returned as a result (a transport failure) both end the span with the error status.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheFailureIsRaisedByTheOperationOrReturnedAsAResult_EndsTheSpanWithTheCode()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		using Activity raisedParent = StartParent();

		// Act
		_ = await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<int>(NetTillerOperations.CONFIG_SEND, "cisco_ios", _ => throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "refused"), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		raisedParent.Stop();
		using Activity returnedParent = StartParent();
		int returned = await executor.RunAsync<int>(NetTillerOperations.CONNECTION_TEST, "cisco_ios", _ => throw new DeviceBusyException("busy"), TestContext.Current.CancellationToken, onTransportFailure: _ => -1).ConfigureAwait(true);
		returnedParent.Stop();

		// Assert
		Activity raised = Assert.Single(SpansOf(raisedParent));
		Assert.Equal((ActivityStatusCode.Error, DeviceErrorCodes.UNSUPPORTED), (raised.Status, raised.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE)));
		Assert.Equal(-1, returned);
		Activity result = Assert.Single(SpansOf(returnedParent));
		Assert.Equal((ActivityStatusCode.Error, DeviceErrorCodes.DEVICE_BUSY), (result.Status, result.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE)));
	}

	/// <summary>
	/// Verifies that the span needs no engine span as its parent: under a span that carries no workflow instance or execution id there is nothing to copy, and the attributes that are known are still set.
	/// </summary>
	[Fact]
	public async Task RunAsync_UnderAParentWithoutWorkflowIds_StillRecordsTheStep()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		using Activity listenedRoot = StartParent(instanceId: null, executionId: null);

		// Act
		await executor.RunAsync(NetTillerOperations.FILE_UPLOAD, deviceType: null, _ => Task.FromResult(1), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		listenedRoot.Stop();
		Activity span = Assert.Single(SpansOf(listenedRoot));
		Assert.Null(span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_INSTANCE_ID));
		Assert.Null(span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_EXECUTION_ID));
		Assert.Equal("unknown", span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE));
		Assert.Equal(NetTillerWorkflowConstants.STEP_FILE_UPLOAD_NAME, span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_STEP_NAME));
	}

	/// <summary>
	/// Verifies that an operation the catalog does not know still gets a span, without step name or version, so a new operation cannot make the step fail.
	/// </summary>
	[Fact]
	public async Task RunAsync_ForAnOperationOutsideTheCatalog_RecordsTheOperationOnly()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		using Activity parent = StartParent();

		// Act
		await executor.RunAsync("test.operation", "cisco_ios", _ => Task.FromResult(1), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		parent.Stop();
		Activity span = Assert.Single(SpansOf(parent));
		Assert.Equal("test.operation", span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_OPERATION));
		Assert.Null(span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_STEP_NAME));
		Assert.Null(span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_STEP_VERSION));
	}

	/// <summary>
	/// Verifies that the workflow instance id and execution id reach the span as attributes and no metric: the instruments of a step (runs, failures, active, duration) are tagged
	/// with the bounded device type, operation and outcome only, whatever ids the span above the step carries, for a run that succeeds and for one that fails.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithWorkflowIdsOnTheParentSpan_PutsThemOnTheSpanAndOnNoMetricTag()
	{
		// Arrange
		const string INSTANCE_ID = "instance-4711-unbounded";
		const string EXECUTION_ID = "execution-4711-unbounded";
		using TestMeterFactory factory = new();
		NetTillerStepExecutor executor = TestHarness.Executor(telemetry: new NetTillerStepTelemetry(factory));
		List<IReadOnlyDictionary<string, object?>> measuredTags = [];
		using MeterListener listener = new();
		listener.InstrumentPublished = (instrument, meterListener) =>
		{
			if (factory.Meters.Contains(instrument.Meter))
			{
				meterListener.EnableMeasurementEvents(instrument);
			}
		};
		listener.SetMeasurementEventCallback<long>((_, _, tags, _) => measuredTags.Add(tags.ToArray().ToDictionary(static tag => tag.Key, static tag => tag.Value)));
		listener.SetMeasurementEventCallback<double>((_, _, tags, _) => measuredTags.Add(tags.ToArray().ToDictionary(static tag => tag.Key, static tag => tag.Value)));
		listener.Start();
		using Activity parent = StartParent(INSTANCE_ID, EXECUTION_ID);

		// Act
		await executor.RunAsync(NetTillerOperations.COMMAND_SEND, "cisco_ios", _ => Task.FromResult(1), TestContext.Current.CancellationToken).ConfigureAwait(true);
		_ = await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<int>(NetTillerOperations.COMMAND_SEND, "cisco_ios", _ => throw new DeviceBusyException("busy"), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		parent.Stop();
		Activity[] spans = SpansOf(parent);
		Assert.Equal(2, spans.Length);
		Assert.All(spans, span =>
		{
			Assert.Equal(INSTANCE_ID, span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_INSTANCE_ID));
			Assert.Equal(EXECUTION_ID, span.GetTagItem(NetTillerStepTracing.ATTRIBUTE_EXECUTION_ID));
		});
		string[] allowedKeys = ["device.type", "operation", "outcome"];
		Assert.NotEmpty(measuredTags);
		Assert.All(measuredTags, tags =>
		{
			Assert.All(tags.Keys, key => Assert.Contains(key, allowedKeys));
			Assert.All(tags.Values, value => Assert.DoesNotContain("4711", value?.ToString() ?? string.Empty, StringComparison.Ordinal));
		});
	}

	/// <summary>
	/// Verifies that a code outside <see cref="DeviceErrorCodes"/> is recorded as <c>other</c> and never as itself: the error type of a span is a bounded set, whatever a classifier answers.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithAClassifierThatAnswersAnUnknownCode_RecordsOtherAsTheErrorType()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		using Activity parent = StartParent();

		// Act
		_ = await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<int>(NetTillerOperations.COMMAND_SEND, "cisco_ios", _ => throw new InvalidOperationException("defect"), TestContext.Current.CancellationToken, classify: _ => "SomethingElse")).ConfigureAwait(true);

		// Assert
		parent.Stop();
		Activity span = Assert.Single(SpansOf(parent));
		Assert.Equal(ActivityStatusCode.Error, span.Status);
		Assert.Equal(NetTillerTelemetryNames.VALUE_OTHER, span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE));
	}

	/// <summary>
	/// Verifies that a step the engine cancelled (a lost lease or a worker shutdown) ends its span in error without a code: it was not a NetTiller failure, so the span names none, and the
	/// exception that leaves the step is a cancellation, not a step failure.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheEngineCancelsTheStep_EndsTheSpanInErrorWithoutACode()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();
		using Activity parent = StartParent();
		using CancellationTokenSource engine = new();
		TaskCompletionSource running = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		Task<int> task = executor.RunAsync<int>(NetTillerOperations.COMMAND_SEND, "cisco_ios", async token =>
		{
			running.TrySetResult();
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return 0;
		}, engine.Token);
		await running.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).ConfigureAwait(true);
		await engine.CancelAsync().ConfigureAwait(true);
		_ = await Assert.ThrowsAsync<OperationCanceledException>(() => task).ConfigureAwait(true);

		// Assert
		parent.Stop();
		Activity span = Assert.Single(SpansOf(parent));
		Assert.Equal(ActivityStatusCode.Error, span.Status);
		Assert.Null(span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE));
	}

	/// <summary>
	/// Verifies that the keys the step copies the workflow ids from are the ones the Workflow engine sets on the span of a step it dispatches (<c>workflow.instance_id</c> and
	/// <c>workflow.execution_id</c>): the engine's own constants are internal to the engine, so the spelling is pinned here, and a rename on either side fails this test instead of
	/// silently dropping the ids from every step span.
	/// </summary>
	[Fact]
	public void TheIdAttributes_AreTheKeysTheEngineSetsOnItsStepSpan()
	{
		// Act and Assert
		Assert.Equal("workflow.instance_id", NetTillerStepTracing.ATTRIBUTE_INSTANCE_ID);
		Assert.Equal("workflow.execution_id", NetTillerStepTracing.ATTRIBUTE_EXECUTION_ID);
	}
}
