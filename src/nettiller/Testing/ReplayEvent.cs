// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// One read of a recording that a replay delivers: the text, and how long after the moment it is counted from it becomes readable.
/// </summary>
/// <param name="Delay">The delay. For a read that stands before the first write of the recording it is counted from the creation of the transport; for a read that follows a write it is counted from the moment that write was accepted.</param>
/// <param name="Text">The text that becomes readable.</param>
internal readonly record struct ReplayEvent(TimeSpan Delay, string Text);
