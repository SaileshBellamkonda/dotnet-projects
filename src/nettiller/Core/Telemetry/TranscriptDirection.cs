// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// What happened in one entry of a session transcript.
/// </summary>
public enum TranscriptDirection
{
	/// <summary>Text the session wrote to the device.</summary>
	Write = 0,

	/// <summary>Text the session read from the device.</summary>
	Read = 1,

	/// <summary>The session closed; the text is empty or a short fixed note.</summary>
	Close = 2,

	/// <summary>The session failed; the text is the one-line, device-text-free description of the failure (see <see cref="DeviceExceptionSanitizer"/>).</summary>
	Error = 3,
}
