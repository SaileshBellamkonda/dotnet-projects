// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Selection;

/// <summary>
/// Represents a file that was renamed or moved.
/// </summary>
/// <param name="OldPath">The path before the change.</param>
/// <param name="NewPath">The path after the change.</param>
public sealed record FileRename(string OldPath, string NewPath);
