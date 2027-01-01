// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Projects;

/// <summary>
/// Represents a project, or a solution, that MSBuild could not evaluate.
/// </summary>
/// <param name="ProjectPath">The full path of the file.</param>
/// <param name="Message">Why it could not be evaluated.</param>
public sealed record ProjectLoadFailure(string ProjectPath, string Message);
