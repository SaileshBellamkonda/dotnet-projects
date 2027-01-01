// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Projects;

/// <summary>
/// Represents a project that a change reaches.
/// </summary>
/// <param name="ProjectPath">The full path of the project file.</param>
/// <param name="IsOwner">Whether a changed file belongs to the project itself.</param>
/// <param name="ChangedFiles">The changed files of the project and of every project it references, directly or not.</param>
public sealed record AffectedProject(string ProjectPath, bool IsOwner, IReadOnlyList<string> ChangedFiles);
