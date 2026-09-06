// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Where a transcript failed, for the log line that reports it.
/// </summary>
internal enum TranscriptFailureCause
{
	/// <summary>The directory could not be created or a path left it.</summary>
	Directory = 0,

	/// <summary>A file could not be created.</summary>
	Open = 1,

	/// <summary>An entry could not be written.</summary>
	Write = 2,

	/// <summary>A file could not be flushed or closed.</summary>
	Close = 3,
}
