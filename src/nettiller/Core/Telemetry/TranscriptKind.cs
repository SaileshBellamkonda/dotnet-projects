// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The kind of conversation a transcript records.
/// </summary>
public enum TranscriptKind
{
	/// <summary>An interactive command-line session.</summary>
	Cli = 0,

	/// <summary>A session of requests and replies that carry structured messages instead of command text (reserved for the package of a message protocol).</summary>
	Rpc = 1,
}
