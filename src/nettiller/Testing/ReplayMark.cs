// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The point of the recorded write stream at which a recorded write is complete, with the reads that follow that write.
/// </summary>
/// <param name="End">The length of the compared text of the recording up to the end of the write.</param>
/// <param name="Events">The reads that follow the write, up to the next write, in the recorded order.</param>
internal sealed record ReplayMark(int End, List<ReplayEvent> Events);
