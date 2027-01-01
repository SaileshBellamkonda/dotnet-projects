// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// One diagnostic of a test run.
/// </summary>
/// <param name="Id">The diagnostic id.</param>
/// <param name="Code">The source text the diagnostic points at.</param>
/// <param name="Message">The message.</param>
internal sealed record Finding(string Id, string Code, string Message);
