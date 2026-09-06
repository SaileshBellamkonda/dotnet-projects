// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Source-generated log messages of the connection layer (event ids 1000 to 1099, see <see cref="NetTillerLogEvents"/>).
/// </summary>
/// <remarks>
/// <para>
/// This is one part of a partial class: the engine adds its messages as further parts, each in the id block of its area. Templates are fixed text and the arguments are bounded values: never device output,
/// credentials, command text, or exception text. A failure the client throws is logged by the operation scope at Debug only, so a failure is not reported twice.
/// </para>
/// </remarks>
internal static partial class NetTillerLog
{
	/// <summary>Logs that a connection probe finished.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="deviceType">The device type (bounded).</param>
	/// <param name="connected">Whether the probe connected.</param>
	/// <param name="outcome">The outcome category (bounded, see <see cref="NetTillerTelemetryNames.Outcomes"/>).</param>
	[LoggerMessage(NetTillerLogEvents.Connection.PROBE_COMPLETED, LogLevel.Information, "Connection probe finished. DeviceType={DeviceType}, Connected={Connected}, Outcome={Outcome}.", EventName = "ConnectionProbeCompleted")]
	internal static partial void ProbeCompleted(ILogger logger, string deviceType, bool connected, string outcome);

	/// <summary>Logs that closing the connection of a session did not finish within the close limit and was abandoned.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host: the endpoint is configuration, and an operator needs it to find the device whose close hung.</param>
	/// <param name="port">The device port.</param>
	/// <param name="deviceType">The device type (bounded).</param>
	/// <param name="timeoutSeconds">The close limit that elapsed, in seconds.</param>
	[LoggerMessage(NetTillerLogEvents.Connection.SESSION_CLOSE_ABANDONED, LogLevel.Warning, "Closing the connection to {Host}:{Port} did not finish within {TimeoutSeconds} seconds and was abandoned; the device slot is released and the rest of the connection is being closed from another thread, but the blocked close keeps a thread. DeviceType={DeviceType}.", EventName = "SessionCloseAbandoned")]
	internal static partial void SessionCloseAbandoned(ILogger logger, string host, int port, string deviceType, double timeoutSeconds);
}
