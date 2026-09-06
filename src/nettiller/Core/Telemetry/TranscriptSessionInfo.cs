// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// What a transcript sink may know about the session it records: an opaque identifier and the device type, and nothing that names the device.
/// </summary>
/// <remarks>
/// <para>
/// The identifier is the same version 7 GUID that the spans of the session carry, so a transcript can be matched to a trace without the file name holding a host, a device name or a user.
/// </para>
/// </remarks>
public sealed record TranscriptSessionInfo
{
	/// <summary>Gets the identifier of the session.</summary>
	/// <value>A GUID, preferably version 7 (<see cref="Guid.CreateVersion7()"/>), so that transcripts sort by start time.</value>
	public required Guid SessionId { get; init; }

	/// <summary>Gets the device type of the session, as the registry knows it.</summary>
	/// <value>A device type; a sink bounds it to a short token before it writes it (see <see cref="NetTillerTelemetry.BoundDeviceType"/>).</value>
	public required string DeviceType { get; init; }

	/// <summary>Gets the kind of conversation.</summary>
	/// <value><see cref="TranscriptKind.Cli"/> by default.</value>
	public TranscriptKind Kind { get; init; } = TranscriptKind.Cli;
}
