// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Projects;

/// <summary>
/// Represents the projects that a change reaches.
/// </summary>
/// <param name="Projects">The owners of the changed files and every project that depends on one, in ordinal order.</param>
/// <param name="UnownedFiles">The changed files that no project owns.</param>
/// <param name="Failures">The projects that could not be evaluated.</param>
public sealed record AffectedProjects(
	IReadOnlyList<AffectedProject> Projects,
	IReadOnlyList<string> UnownedFiles,
	IReadOnlyList<ProjectLoadFailure> Failures)
{
	/// <summary>Gets a value indicating whether every project was evaluated.</summary>
	/// <value><see langword="false"/> when a project or a reference can be missing from <see cref="Projects"/>.</value>
	public bool IsComplete => Failures.Count == 0;
}
