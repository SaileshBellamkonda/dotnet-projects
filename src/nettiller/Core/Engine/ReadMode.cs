// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// How a read decides that it is finished.
/// </summary>
internal enum ReadMode
{
	/// <summary>The read ends when one of its patterns matches (then the settle time may extend it); the normal mode.</summary>
	Pattern = 0,

	/// <summary>The read ends when the channel has been silent for the settle time. Used only when a caller asks for it explicitly (timing reads, detection probes), because it always costs the quiet period.</summary>
	Quiet = 1,
}
