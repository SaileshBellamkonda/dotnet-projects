// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Loads a solution, picks the symbol of a name and reports its impact.
/// </summary>
/// <remarks>
/// The application registers the installed MSBuild with <c>MSBuildLocator</c> before the first call, and the projects
/// have to be restored. Loading evaluates and runs targets of the repository.
/// </remarks>
public static class ImpactService
{
	private const int MAX_USES_PER_MEMBER = 5;

	private const string PARTIAL = "Not everything was loaded, evaluated inside the workspace or restored, so what is listed is partial.";

	/// <summary>
	/// Answers one question about the impact of a symbol.
	/// </summary>
	/// <param name="request">What to ask about.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a value of <paramref name="request"/> is not usable.</exception>
	/// <exception cref="FileNotFoundException">Thrown when the solution does not exist.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public static async Task<ImpactReport> AnalyzeAsync(ImpactRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.MaxResults);

		Dictionary<string, string> properties = new() { ["Configuration"] = request.Configuration };
		SolutionLoader loader = new(request.Root, properties);
		using LoadedWorkspace workspace = await loader.LoadAsync(request.Solution, cancellationToken).ConfigureAwait(false);

		string? id = request.Id;
		if (id is null)
		{
			SymbolMatches matches = await new SymbolSearch(workspace)
				.FindAsync(request.Name, request.MaxResults, cancellationToken)
				.ConfigureAwait(false);
			if (matches.Symbols.Count == 0)
			{
				return Report(request, workspace, ImpactStatus.NotFound, matches.IsComplete, $"No symbol is named '{request.Name}'.");
			}

			if (matches.Symbols.Count + matches.OmittedCount > 1)
			{
				return Report(request, workspace, ImpactStatus.Ambiguous, matches.IsComplete, $"'{request.Name}' stands for several symbols; pick one with its id.") with
				{
					Candidates = matches.Symbols,
					OmittedCandidates = matches.OmittedCount,
				};
			}

			id = matches.Symbols[0].Id;
		}

		SymbolImpact? impact = await new ImpactAnalyzer(workspace)
			.AnalyzeAsync(id, request.MaxResults, cancellationToken)
			.ConfigureAwait(false);
		if (impact is null)
		{
			return Report(request, workspace, ImpactStatus.NotFound, workspace.IsComplete, $"No symbol has the id '{id}'.");
		}

		return Report(request, workspace, ImpactStatus.Listed, impact.IsComplete, detail: null) with
		{
			Symbol = id,
			Members = [.. impact.Members.Select(static member => member with { References = [.. member.References.Take(MAX_USES_PER_MEMBER)] })],
			OmittedMembers = impact.OmittedMemberCount,
			Projects = [.. impact.Projects.Take(request.MaxResults)],
			OmittedProjects = Math.Max(0, impact.Projects.Count - request.MaxResults),
			TestProjects = [.. impact.TestProjects.Take(request.MaxResults)],
			OmittedTestProjects = Math.Max(0, impact.TestProjects.Count - request.MaxResults),
		};
	}

	private static ImpactReport Report(ImpactRequest request, LoadedWorkspace workspace, ImpactStatus status, bool complete, string? detail)
		=> new()
		{
			Status = status,
			IsComplete = complete,
			Detail = complete ? detail : detail is null ? PARTIAL : detail + " " + PARTIAL,
			WorkspaceRoot = request.Root,
			UnknownProjects = [.. workspace.UnknownProjects.Take(request.MaxResults)],
			OmittedUnknownProjects = Math.Max(0, workspace.UnknownProjects.Count - request.MaxResults),
			Failures = [.. workspace.Failures.Take(request.MaxResults)],
			OmittedFailures = Math.Max(0, workspace.Failures.Count - request.MaxResults),
		};
}
