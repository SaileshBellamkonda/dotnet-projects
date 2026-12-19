// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The operations the client runs against a device, each with its own span.
/// </summary>
/// <remarks>
/// <para>
/// Every member is run by the client and has the span at the same position of <see cref="NetTillerTelemetryCatalog.Spans"/>. A commit that a configuration send requests runs inside the
/// <see cref="ConfigSend"/> span and has no span of its own. An operation that the client does not run (a remote procedure call of another protocol, a getter) has no member: it is added to this enumeration, to
/// <see cref="NetTillerTelemetryNames"/> and to <see cref="NetTillerTelemetryCatalog"/> together with the code that runs it.
/// </para>
/// </remarks>
internal enum NetTillerOperation
{
	/// <summary>Opening a device session, or probing a connection (<see cref="NetTillerTelemetryNames.SPAN_CONNECT"/>).</summary>
	Connect = 0,

	/// <summary>Sending a command or a batch of commands (<see cref="NetTillerTelemetryNames.SPAN_COMMAND"/>).</summary>
	Command = 1,

	/// <summary>Sending configuration lines (<see cref="NetTillerTelemetryNames.SPAN_CONFIG_SEND"/>).</summary>
	ConfigSend = 2,

	/// <summary>Retrieving a configuration (<see cref="NetTillerTelemetryNames.SPAN_CONFIG_GET"/>).</summary>
	ConfigGet = 3,

	/// <summary>Transferring a file (<see cref="NetTillerTelemetryNames.SPAN_FILE_TRANSFER"/>).</summary>
	FileTransfer = 4,

	/// <summary>Detecting the device type (<see cref="NetTillerTelemetryNames.SPAN_DETECT"/>).</summary>
	Detect = 5,

	/// <summary>Running a typed operation of a management protocol (<see cref="NetTillerTelemetryNames.SPAN_OPERATION"/>).</summary>
	Management = 6,
}
