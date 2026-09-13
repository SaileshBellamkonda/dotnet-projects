// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Source-generated log messages of the activity layer: the one line per failed activity attempt.
/// </summary>
/// <remarks>
/// <para>
/// The activity layer owns the failure log of an activity: the Core client logs what it throws only at Debug level, so a failed
/// attempt is reported exactly once, here. A failure that is classified (every <c>[NT:Code]</c> mapping except <c>Unknown</c>) is a
/// single line at <see cref="LogLevel.Warning"/> without an exception object or stack trace; an unclassified failure is a defect and is
/// logged at <see cref="LogLevel.Error"/> with its exception.
/// </para>
/// <para>
/// The messages carry the operation (one of <see cref="NetTillerOperations"/>), the error code, the bounded device type, the device the
/// activity addressed (host and port, as the Core client's own log lines carry them; <c>unspecified</c> when the call site does not pass
/// the target), and the exception type name. They never carry the failure message, which can quote a configuration line or device output.
/// </para>
/// </remarks>
internal static partial class NetTillerActivityLog
{
	/// <summary>Logs that an activity attempt failed with a classified error.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="operation">The operation name.</param>
	/// <param name="code">The <see cref="DeviceErrorCodes"/> value.</param>
	/// <param name="deviceType">The bounded device type tag.</param>
	/// <param name="device">The device (host and port) the activity addressed, or <c>unspecified</c>.</param>
	/// <param name="exceptionType">The type name of the originating exception.</param>
	[LoggerMessage(LogLevel.Warning, "NetTiller activity {operation} failed. Code={code}, DeviceType={deviceType}, Device={device}, Error={exceptionType}.")]
	internal static partial void ClassifiedFailure(ILogger logger, string operation, string code, string deviceType, string device, string exceptionType);

	/// <summary>Logs that an activity attempt failed with an error that no code describes.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="exception">The failure.</param>
	/// <param name="operation">The operation name.</param>
	/// <param name="code">The code of the failure: <c>Unknown</c>, or <c>UnknownAfterChange</c> for a command that may have changed the device.</param>
	/// <param name="deviceType">The bounded device type tag.</param>
	/// <param name="device">The device (host and port) the activity addressed, or <c>unspecified</c>.</param>
	[LoggerMessage(LogLevel.Error, "NetTiller activity {operation} failed with an unclassified error. Code={code}, DeviceType={deviceType}, Device={device}.")]
	internal static partial void UnclassifiedFailure(ILogger logger, Exception exception, string operation, string code, string deviceType, string device);
}
