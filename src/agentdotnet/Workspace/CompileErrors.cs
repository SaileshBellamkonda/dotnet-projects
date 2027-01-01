// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Finds the projects that do not compile, in which a use of a symbol can be missed.
/// </summary>
internal static class CompileErrors
{
	private const string REASON = "The project has compile errors, so uses in it can be missed.";

	// A missing entry point hides no use, and a generated one can be absent from a design-time build.
	private const string NO_ENTRY_POINT = "CS5001";

	/// <summary>
	/// Gets an entry for each of the projects in the workspace that has compile errors, ordered by path.
	/// </summary>
	public static async Task<IReadOnlyList<UnknownProject>> FindAsync(
		LoadedWorkspace workspace,
		IEnumerable<Project> projects,
		CancellationToken cancellationToken)
	{
		SortedSet<string> broken = new(SolutionLoader.PathComparer);
		foreach (Project project in projects)
		{
			if (project.FilePath is not { } path || !workspace.Contains(path) || broken.Contains(path))
			{
				continue;
			}

			Compilation? compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);

			// The default severity: a warning raised to an error leaves the symbols resolved.
			if (compilation?.GetDiagnostics(cancellationToken).Any(static diagnostic =>
				diagnostic.DefaultSeverity == DiagnosticSeverity.Error && diagnostic.Id != NO_ENTRY_POINT) == true)
			{
				_ = broken.Add(path);
			}
		}

		return [.. broken.Select(static path => new UnknownProject(path, REASON))];
	}
}
