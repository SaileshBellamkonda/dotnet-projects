// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Verification;

/// <summary>
/// A trace read for replay.
/// </summary>
internal sealed record ConcurrencyTrace(string Path, string Trace);
