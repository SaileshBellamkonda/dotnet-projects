// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

/// <summary>
/// Starts the span that wraps one NetTiller step and records how it ended.
/// </summary>
/// <remarks>
/// <para>
/// The span is started from <see cref="NetTillerTelemetry.ActivitySource"/>, the source the Core client uses, so a host that subscribes to <see cref="NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME"/> sees the step
/// as the parent of the Core spans (<c>nettiller.command</c>, <c>nettiller.config.send</c>, and so on) that the client starts underneath it. It is a child of whatever span is current when the step runs: the
/// span of the step that the Workflow engine starts (when a listener subscribes to the engine's source), otherwise the caller's span, or none.
/// </para>
/// <para>
/// The name of the span is <c>nettiller.step.&lt;operation&gt;</c> for one of the eleven operations of <see cref="NetTillerOperations"/>, a closed set. The attributes are the step name and version
/// (the <c>STEP_*</c> constants of the contract), the operation, the bounded device type, and, copied from the span of the engine's step, the instance id and the execution id of the workflow that scheduled the step. The
/// ids are attributes of the span only: they are unbounded, so they never become a tag of a metric (<see cref="NetTillerStepTelemetry"/> tags only the device type, the operation, and the outcome). The host and the
/// port of the device are not attributes of this span (the Core span has them), and no message, command, output or secret is ever recorded: a failure sets the status to error and <c>error.type</c> to
/// the bounded error code, nothing more.
/// </para>
/// <para>
/// A step that is called directly, with no engine span above it (a test, a host that invokes the step itself), has no ids to copy, and the two attributes are then absent.
/// </para>
/// </remarks>
internal static class NetTillerStepTracing
{
	/// <summary>The prefix of the span name; the operation follows it.</summary>
	internal const string SPAN_PREFIX = "nettiller.step.";

	/// <summary>The attribute that holds the name of the step (without a service key).</summary>
	internal const string ATTRIBUTE_STEP_NAME = "goldbull.nettiller.step.name";

	/// <summary>The attribute that holds the version of the step.</summary>
	internal const string ATTRIBUTE_STEP_VERSION = "goldbull.nettiller.step.version";

	/// <summary>The attribute that holds the operation.</summary>
	internal const string ATTRIBUTE_OPERATION = "goldbull.nettiller.operation";

	/// <summary>The attribute, and the tag of the engine's step span it is copied from, that holds the instance id of the workflow.</summary>
	internal const string ATTRIBUTE_INSTANCE_ID = "workflow.instance_id";

	/// <summary>The attribute, and the tag of the engine's step span it is copied from, that holds the execution id of the workflow.</summary>
	internal const string ATTRIBUTE_EXECUTION_ID = "workflow.execution_id";

	/// <summary>
	/// Starts the span of a step run.
	/// </summary>
	/// <param name="operation">The operation, one of <see cref="NetTillerOperations"/>.</param>
	/// <param name="deviceType">The device type of the target, or <see langword="null"/>; it is bounded before it becomes an attribute.</param>
	/// <returns>The started span, or <see langword="null"/> when nobody listens to <see cref="NetTillerTelemetry.ActivitySource"/>.</returns>
	internal static Activity? Start(string operation, string? deviceType)
	{
		Activity? parent = Activity.Current;
		Activity? span = NetTillerTelemetry.ActivitySource.StartActivity(SPAN_PREFIX + operation, ActivityKind.Internal);
		if (span is null)
		{
			return null;
		}

		if (NetTillerOperations.Find(operation) is { } info)
		{
			_ = span.SetTag(ATTRIBUTE_STEP_NAME, info.StepName);
			_ = span.SetTag(ATTRIBUTE_STEP_VERSION, info.StepVersion);
		}

		_ = span.SetTag(ATTRIBUTE_OPERATION, operation);
		_ = span.SetTag(NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE, NetTillerTelemetry.BoundDeviceType(deviceType));
		CopyTag(parent, span, ATTRIBUTE_INSTANCE_ID);
		CopyTag(parent, span, ATTRIBUTE_EXECUTION_ID);
		return span;
	}

	/// <summary>
	/// Records that the step failed.
	/// </summary>
	/// <param name="span">The span from <see cref="Start"/>, or <see langword="null"/>.</param>
	/// <param name="code">The <see cref="DeviceErrorCodes"/> value of the failure; any other value is recorded as <c>other</c>.</param>
	internal static void Fail(Activity? span, string code)
	{
		if (span is null)
		{
			return;
		}

		_ = span.SetTag(NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE, DeviceErrorCodes.IsKnown(code) ? code : NetTillerTelemetryNames.VALUE_OTHER);
		_ = span.SetStatus(ActivityStatusCode.Error);
	}

	private static void CopyTag(Activity? from, Activity to, string key)
	{
		if (from?.GetTagItem(key) is string value && value.Length > 0)
		{
			_ = to.SetTag(key, value);
		}
	}
}
