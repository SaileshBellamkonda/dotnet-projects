// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Changes;

/// <summary>
/// Represents one changed file of a work tree.
/// </summary>
/// <param name="Path">The full path of the file, with the separators of the platform.</param>
/// <param name="Kind">How the file changed.</param>
/// <param name="PreviousPath">The full path the file had before a rename, or <see langword="null"/> for another change.</param>
public sealed record ChangedFile(string Path, ChangeKind Kind, string? PreviousPath = null);
