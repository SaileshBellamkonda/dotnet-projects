// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;

using GoldBull.NetTiller.Core.Telemetry;
using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests of the span that wraps an activity: its name and attributes, its parent, and that it records how the activity ended without recording anything a device sent.
/// </summary>
/// <remarks>
/// An <see cref="ActivityListener"/> is process-wide and the test classes run in parallel, so every test starts a parent span of its own and looks only at the spans of that trace.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerActivityTracingTests : IDisposable
{
	private const string TEST_SOURCE_NAME = "GoldBull.Test.NetTillerActivityTracing";

	private static readonly ActivitySource _testSource = new(TEST_SOURCE_NAME);

	private readonly ConcurrentBag<Activity> _stopped = [];

	private readonly ActivityListener _listener;

	/// <summary>
	/// Initializes a new instance of the <see cref="NetTillerActivityTracingTests"/> class and starts listening to the NetTiller source and the test source.
	/// </summary>
	public NetTillerActivityTracingTests()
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
		Activity parent = _testSource.StartActivity("activity:Test") ?? throw new InvalidOperationException("The test listener did not sample the parent span.");
		_ = parent.SetTag(NetTillerActivityTracing.ATTRIBUTE_INSTANCE_ID, instanceId);
		_ = parent.SetTag(NetTillerActivityTracing.ATTRIBUTE_EXECUTION_ID, executionId);
		return parent;
	}

	private Activity[] SpansOf(Activity parent) => [.. _stopped.Where(span => span.TraceId == parent.TraceId && span.Source.Name == NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME)];

	/// <summary>
	/// Verifies, for every operation, that the activity runs inside a span named for its operation, parented on the span that is current (the DurableTask span of the activity), with
	/// the name and version of the activity, the operation, the bounded device type, and the instance and execution ids copied from the parent as attributes of the span.
	/// </summary>
	/// <param name="operation">The operation.</param>
	/// <param name="activityName">The activity name from the contract.</param>
	/// <param name="activityVersion">The activity version from the contract.</param>
	[Theory]
	[MemberData(nameof(Operations))]
	public async Task RunAsync_StartsASpanForTheOperationUnderTheCurrentSpan(string operation, string activityName, string activityVersion)
	{
		// Arrange
		NetTillerActivityExecutor executor = TestHarness.Executor();
		using Activity parent = StartParent();

		// Act
		await executor.RunAsync(operation, "cisco_ios", _ => Task.FromResult(1)).ConfigureAwait(true);

		// Assert
		parent.Stop();
		Activity span = Assert.Single(SpansOf(parent));
		Assert.Equal($"nettiller.activity.{operation}", span.OperationName);
		Assert.Equal(ActivityKind.Internal, span.Kind);
		Assert.Equal(parent.SpanId, span.ParentSpanId);
		Assert.Equal(activityName, span.GetTagItem(NetTillerActivityTracing.ATTRIBUTE_ACTIVITY_NAME));
		Assert.Equal(activityVersion, span.GetTagItem(NetTillerActivityTracing.ATTRIBUTE_ACTIVITY_VERSION));
		Assert.Equal(operation, span.GetTagItem(NetTillerActivityTracing.ATTRIBUTE_OPERATION));
		Assert.Equal("cisco_ios", span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE));
		Assert.Equal("instance-1", span.GetTagItem(NetTillerActivityTracing.ATTRIBUTE_INSTANCE_ID));
		Assert.Equal("execution-1", span.GetTagItem(NetTillerActivityTracing.ATTRIBUTE_EXECUTION_ID));
		Assert.Equal(ActivityStatusCode.Unset, span.Status);
		Assert.Null(span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE));
	}

	/// <summary>Gets every operation with the name and version of its activity.</summary>
	public static TheoryData<string, string, string> Operations => [.. NetTillerOperations.Catalog.Select(static info => (info.Operation, info.ActivityName, info.ActivityVersion))];

	/// <summary>
	/// Verifies that a failure ends the span with the error status and the bounded code, and records neither the message nor any text of the exception: the span of a
	/// failed attempt cannot carry what a device printed.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheOperationFails_EndsTheSpanWithTheCodeAndNothingElse()
	{
		// Arrange
		NetTillerActivityExecutor executor = TestHarness.Executor();
		using Activity parent = StartParent();

		// Act
		_ = await Assert.ThrowsAsync<DurableTaskFailureException>(() => executor.RunAsync<int>(NetTillerOperations.COMMAND_SEND, "cisco_ios", _ => throw new DeviceAuthenticationException("the device said: Sup3r-Secret"))).ConfigureAwait(true);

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
		NetTillerActivityExecutor executor = TestHarness.Executor();
		using Activity raisedParent = StartParent();

		// Act
		_ = await Assert.ThrowsAsync<DurableTaskFailureException>(() => executor.RunAsync<int>(NetTillerOperations.CONFIG_SEND, "cisco_ios", _ => throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "refused"))).ConfigureAwait(true);
		raisedParent.Stop();
		using Activity returnedParent = StartParent();
		int returned = await executor.RunAsync<int>(NetTillerOperations.CONNECTION_TEST, "cisco_ios", _ => throw new DeviceBusyException("busy"), onTransportFailure: _ => -1).ConfigureAwait(true);
		returnedParent.Stop();

		// Assert
		Activity raised = Assert.Single(SpansOf(raisedParent));
		Assert.Equal((ActivityStatusCode.Error, DeviceErrorCodes.UNSUPPORTED), (raised.Status, raised.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE)));
		Assert.Equal(-1, returned);
		Activity result = Assert.Single(SpansOf(returnedParent));
		Assert.Equal((ActivityStatusCode.Error, DeviceErrorCodes.DEVICE_BUSY), (result.Status, result.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE)));
	}

	/// <summary>
	/// Verifies that the span needs no DurableTask parent: under a span that carries no instance or execution id there is nothing to copy, and the attributes that are known are still set.
	/// </summary>
	[Fact]
	public async Task RunAsync_UnderAParentWithoutOrchestrationIds_StillRecordsTheActivity()
	{
		// Arrange
		NetTillerActivityExecutor executor = TestHarness.Executor();
		using Activity listenedRoot = StartParent(instanceId: null, executionId: null);

		// Act
		await executor.RunAsync(NetTillerOperations.FILE_UPLOAD, deviceType: null, _ => Task.FromResult(1)).ConfigureAwait(true);

		// Assert
		listenedRoot.Stop();
		Activity span = Assert.Single(SpansOf(listenedRoot));
		Assert.Null(span.GetTagItem(NetTillerActivityTracing.ATTRIBUTE_INSTANCE_ID));
		Assert.Null(span.GetTagItem(NetTillerActivityTracing.ATTRIBUTE_EXECUTION_ID));
		Assert.Equal("unknown", span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE));
		Assert.Equal(NetTillerDTFxConstants.ACT_FILE_UPLOAD_NAME, span.GetTagItem(NetTillerActivityTracing.ATTRIBUTE_ACTIVITY_NAME));
	}

	/// <summary>
	/// Verifies that an operation the catalog does not know still gets a span, without activity name or version, so a new operation cannot make the activity fail.
	/// </summary>
	[Fact]
	public async Task RunAsync_ForAnOperationOutsideTheCatalog_RecordsTheOperationOnly()
	{
		// Arrange
		NetTillerActivityExecutor executor = TestHarness.Executor();
		using Activity parent = StartParent();

		// Act
		await executor.RunAsync("test.operation", "cisco_ios", _ => Task.FromResult(1)).ConfigureAwait(true);

		// Assert
		parent.Stop();
		Activity span = Assert.Single(SpansOf(parent));
		Assert.Equal("test.operation", span.GetTagItem(NetTillerActivityTracing.ATTRIBUTE_OPERATION));
		Assert.Null(span.GetTagItem(NetTillerActivityTracing.ATTRIBUTE_ACTIVITY_NAME));
		Assert.Null(span.GetTagItem(NetTillerActivityTracing.ATTRIBUTE_ACTIVITY_VERSION));
	}
}
