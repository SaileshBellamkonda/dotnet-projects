// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Says which members, projects and test projects a change of a symbol can reach.
/// </summary>
public sealed class ImpactAnalyzer
{
	private const int DEFAULT_MAX_RESULTS = 100;

	private readonly LoadedWorkspace _workspace;

	private readonly SymbolSearch _search;

	/// <summary>
	/// Initializes an analyzer over a loaded solution.
	/// </summary>
	/// <param name="workspace">The loaded solution, which stays owned by the caller.</param>
	public ImpactAnalyzer(LoadedWorkspace workspace)
	{
		ArgumentNullException.ThrowIfNull(workspace);

		_workspace = workspace;
		_search = new SymbolSearch(workspace);
	}

	/// <summary>
	/// Computes the impact of one symbol.
	/// </summary>
	/// <param name="id">The <see cref="FoundSymbol.Id"/> of the symbol.</param>
	/// <param name="maxResults">The most members to return; projects and test projects are never cut.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the impact, or <see langword="null"/> when the loaded solution declares no
	/// symbol of that id.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is not a symbol id.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxResults"/> is not positive.</exception>
	public async Task<SymbolImpact?> AnalyzeAsync(
		string id,
		int maxResults = DEFAULT_MAX_RESULTS,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxResults);

		if (await _search.CollectUsesAsync(id, cancellationToken).ConfigureAwait(false) is not { } uses)
		{
			return null;
		}

		List<(string Id, string Name, string Project, Location Location)> found = [];
		List<ReferenceLocation> inSource = [.. uses.References.Where(static reference => reference.Location.IsInSource)];
		List<ReferenceLocation> inside =
		[
			.. inSource.Where(reference => _workspace.Contains(reference.Location.SourceTree!.FilePath)
				&& _workspace.Contains(reference.Document.Project.FilePath ?? string.Empty)),
		];
		foreach (ReferenceLocation reference in inside)
		{
			ISymbol? member = await FindMemberAsync(reference, cancellationToken).ConfigureAwait(false);
			if (member is not null && SymbolSearch.GetId(member) is { } memberId)
			{
				found.Add((
					memberId,
					member.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat),
					reference.Document.Project.FilePath ?? reference.Document.Project.Name,
					reference.Location));
			}
		}

		List<ReferencingMember> members =
		[
			.. found.GroupBy(static use => (use.Id, use.Project))
				.OrderBy(static group => group.Key.Id, StringComparer.Ordinal)
				.ThenBy(static group => group.Key.Project, SolutionLoader.PathComparer)
				.Select(static group => new ReferencingMember(
					group.Key.Id,
					group.First().Name,
					group.Key.Project,
					SymbolSearch.Order(group.Select(static use => use.Location)))),
		];

		// The tests are sought from every project, and only then is what lies outside the workspace left out.
		List<string> usingProjects = Paths(uses.References.Select(static reference => reference.Document.Project));
		List<string> declaring = Paths(uses.Declaring);
		List<string> allProjects = [.. usingProjects.Union(declaring, SolutionLoader.PathComparer).Order(SolutionLoader.PathComparer)];
		List<string> projects = [.. allProjects.Where(_workspace.Contains)];

		// A use can hide in any project that compiles against a declaring one, not only where one was found.
		ProjectDependencyGraph graph = _workspace.Solution.GetProjectDependencyGraph();
		IEnumerable<Project> searched = uses.Declaring
			.Select(static project => project.Id)
			.SelectMany(id => graph.GetProjectsThatTransitivelyDependOnThisProject(id).Prepend(id))
			.Distinct()
			.Select(id => _workspace.Solution.GetProject(id)!);
		IReadOnlyList<UnknownProject> broken = await CompileErrors.FindAsync(_workspace, searched, cancellationToken).ConfigureAwait(false);

		cancellationToken.ThrowIfCancellationRequested();
		ProjectDependants? dependants = ProjectDependants.Evaluate(EvaluatedProjects(), _workspace.Properties);
		IReadOnlyList<ReachingTestProject> reaching = dependants?.TestProjectsReaching(
			[.. usingProjects.Select(static path => (path, "uses")), .. declaring.Select(static path => (path, "declares"))]) ?? [];
		IReadOnlyList<ReachingTestProject> testProjects = [.. reaching.Where(test => _workspace.Contains(test.Project))];
		bool leftOut = inside.Count < inSource.Count || projects.Count < allProjects.Count || testProjects.Count < reaching.Count;

		return new SymbolImpact(
			[.. members.Take(maxResults)],
			projects,
			testProjects,
			Math.Max(0, members.Count - maxResults),
			broken,
			_workspace.IsComplete && dependants is { HasUnrestoredProjects: false } && !leftOut && broken.Count == 0);
	}

	private static List<string> Paths(IEnumerable<Project> projects) =>
	[
		.. projects.Select(static project => project.FilePath)
			.OfType<string>()
			.Distinct(SolutionLoader.PathComparer)
			.Order(SolutionLoader.PathComparer),
	];

	// A use outside any member, such as a using directive, has none.
	private static async Task<ISymbol?> FindMemberAsync(ReferenceLocation reference, CancellationToken cancellationToken)
	{
		SyntaxNode? root = await reference.Document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
		SemanticModel? model = await reference.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
		if (root is null || model is null)
		{
			return null;
		}

		SyntaxNode? node = root.FindToken(reference.Location.SourceSpan.Start, findInsideTrivia: true).Parent;
		foreach (SyntaxNode candidate in node?.AncestorsAndSelf() ?? [])
		{
			ISymbol? member = candidate switch
			{
				BaseFieldDeclarationSyntax field => model.GetDeclaredSymbol(field.Declaration.Variables[0], cancellationToken),
				BaseNamespaceDeclarationSyntax => null,
				GlobalStatementSyntax => model.GetEnclosingSymbol(reference.Location.SourceSpan.Start, cancellationToken),
				MemberDeclarationSyntax declaration => model.GetDeclaredSymbol(declaration, cancellationToken),
				_ => null,
			};
			if (member is not null)
			{
				return member;
			}
		}

		return null;
	}

	// A project that did not load may not evaluate, and one such project fails the whole graph.
	private IEnumerable<string> EvaluatedProjects()
	{
		HashSet<string> unloaded = new(
			_workspace.UnknownProjects
				.Where(static project => project.Reason is SolutionLoader.NOT_LOADED or SolutionLoader.NO_SOURCE_FILES)
				.Select(static project => project.Path),
			SolutionLoader.PathComparer);
		return Paths(_workspace.Solution.Projects).Where(path => !unloaded.Contains(path));
	}
}
