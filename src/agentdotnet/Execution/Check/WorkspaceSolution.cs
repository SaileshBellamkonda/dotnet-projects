// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Changes;

namespace GoldBull.AgentDotNet.Execution.Check;

/// <summary>
/// The workspace of a folder and the solution in it, found the way a check finds them.
/// </summary>
/// <param name="Root">The root of the git work tree, or <see langword="null"/> without one.</param>
/// <param name="Solution">The full path of the solution, or <see langword="null"/> when none was found.</param>
/// <param name="Problem">Why there is no solution, or <see langword="null"/> when there is one. Git writes a part of it, so it is data.</param>
public sealed record WorkspaceSolution(string? Root, string? Solution, string? Problem)
{
	/// <summary>
	/// Finds the workspace of a folder and its solution.
	/// </summary>
	/// <param name="directory">The folder to start from, inside a git work tree.</param>
	/// <param name="solutionPath">A solution, solution filter or project, relative to the folder or full; <see langword="null"/> takes the only solution of the folder or above it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what was found.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="directory"/> is blank.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public static async Task<WorkspaceSolution> FindAsync(string directory, string? solutionPath = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);

		GitChangeResult changes = await new GitChangeSource().ReadAsync(directory, baseRef: null, cancellationToken).ConfigureAwait(false);
		if (!changes.Succeeded)
		{
			return new WorkspaceSolution(null, null, changes.Failure);
		}

		string? solution = CheckService.FindSolution(directory, solutionPath, changes.WorkTreeRoot, out string? problem);
		return new WorkspaceSolution(changes.WorkTreeRoot, solution, problem);
	}
}
