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

	/// <summary>A session of typed messages. Only schema <c>/2</c> has it.</summary>
	[Experimental("GBNP0003", Message = "Typed message transcripts are experimental: no protocol package writes them yet and the format may change in a minor release.")]
	Rpc = 1,
}
