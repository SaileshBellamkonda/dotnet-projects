// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Rename;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Previews a rename or a signature change of one symbol of a solution, and writes it on request.
/// </summary>
/// <remarks>
/// <para>
/// The application registers the installed MSBuild with <c>MSBuildLocator</c> before the first call, and the projects
/// have to be restored. Loading evaluates and runs targets of the repository.
/// </para>
/// <para>
/// A change is refused when it would write outside the workspace or into a generated file, or would add a compile error.
/// Uses that no compiler sees, such as by reflection or by name in a configuration, are not changed.
/// </para>
/// </remarks>
public static class RefactoringService
{
	private const string PARTIAL = "The change may not reach every use; see the warnings and the unknown projects.";

	/// <summary>
	/// Previews or applies a rename.
	/// </summary>
	/// <param name="request">What to rename.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a value of <paramref name="request"/> is not usable.</exception>
	/// <exception cref="FileNotFoundException">Thrown when the solution does not exist.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public static Task<RefactoringReport> RenameAsync(RenameRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		string name = request.NewName;
		if (!SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None)
		{
			return Task.FromResult(new RefactoringReport
			{
				Status = RefactoringStatus.Refused,
				Detail = $"'{name}' is not a C# identifier.",
				WorkspaceRoot = request.Root,
			});
		}

		return RunAsync(
			request,
			async (solution, symbol, token) =>
			{
				if (symbol is not (INamedTypeSymbol or IFieldSymbol or IPropertySymbol { IsIndexer: false } or IEventSymbol
					or IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation }))
				{
					return (null, [], "Only types and named members can be renamed; rename a type to rename its constructors.");
				}

				if (symbol.Name == name)
				{
					return (null, [], "Nothing would change.");
				}

				if (symbol is not INamedTypeSymbol
					&& await MethodFamily.FindAsync(symbol, solution, token).ConfigureAwait(false) is null)
				{
					return (null, [], "It overrides or implements a member outside the solution.");
				}

				Solution changed = await Renamer
					.RenameSymbolAsync(solution, symbol, new SymbolRenameOptions(RenameOverloads: false), name, token)
					.ConfigureAwait(false);
				List<string> notes = symbol is INamedTypeSymbol && symbol.Locations.Any(location =>
					Path.GetFileNameWithoutExtension(location.SourceTree?.FilePath) == symbol.Name)
					? [$"The file named after '{symbol.Name}' keeps its name."]
					: [];
				return (changed, notes, null);
			},
			cancellationToken);
	}

	/// <summary>
	/// Previews or applies a change of the parameters of a method.
	/// </summary>
	/// <param name="request">Which method gets which parameters.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a value of <paramref name="request"/> is not usable.</exception>
	/// <exception cref="FileNotFoundException">Thrown when the solution does not exist.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public static Task<RefactoringReport> ChangeSignatureAsync(SignatureRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync(
			request,
			(solution, symbol, token) => SignatureRewriter.RewriteAsync(solution, symbol, request.Parameters, token),
			cancellationToken);
	}

	private static async Task<RefactoringReport> RunAsync(
		RefactoringRequest request,
		Func<Solution, ISymbol, CancellationToken, Task<(Solution? Changed, IReadOnlyList<string> Notes, string? Refusal)>> rewrite,
		CancellationToken cancellationToken)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.MaxResults);

		Dictionary<string, string> properties = new() { ["Configuration"] = request.Configuration };
		SolutionLoader loader = new(request.Root, properties);
		using LoadedWorkspace workspace = await loader.LoadAsync(request.Solution, cancellationToken).ConfigureAwait(false);
		string root = WorkspacePath.Resolve(request.Root, Environment.CurrentDirectory);

		string? id = request.Id;
		if (id is null)
		{
			SymbolMatches matches = await new SymbolSearch(workspace)
				.FindAsync(request.Name, request.MaxResults, cancellationToken)
				.ConfigureAwait(false);
			if (matches.Symbols.Count + matches.OmittedCount > 1)
			{
				return Report(request, root, workspace, RefactoringStatus.Ambiguous, $"'{request.Name}' stands for several symbols; pick one with its id.") with
				{
					Candidates = matches.Symbols,
					OmittedCandidates = matches.OmittedCount,
				};
			}

			if (matches.Symbols.Count == 0)
			{
				return Report(request, root, workspace, RefactoringStatus.NotFound, $"No symbol is named '{request.Name}'.");
			}

			id = matches.Symbols[0].Id;
		}

		(ISymbol? symbol, Project? declaring) = await ResolveAsync(workspace.Solution, id, cancellationToken).ConfigureAwait(false);
		if (symbol is null || declaring is null)
		{
			return Report(request, root, workspace, RefactoringStatus.NotFound, $"No symbol has the id '{id}'.");
		}

		(Solution? changed, IReadOnlyList<string> notes, string? refusal) =
			await rewrite(workspace.Solution, symbol, cancellationToken).ConfigureAwait(false);
		SolutionChange? change = null;
		if (changed is not null)
		{
			(change, refusal) = await SolutionChange.CreateAsync(workspace, root, changed, cancellationToken).ConfigureAwait(false);
		}

		if (change is null)
		{
			return Report(request, root, workspace, RefactoringStatus.Refused, refusal) with { Symbol = id };
		}

		IReadOnlyList<string> errors = await change.FindNewErrorsAsync(workspace.Solution, cancellationToken).ConfigureAwait(false);
		if (errors.Count > 0)
		{
			return Report(
				request,
				root,
				workspace,
				RefactoringStatus.Refused,
				$"The changed code would not compile: {string.Join("; ", errors.Take(3))}") with
			{ Symbol = id };
		}

		// A project that does not compile may hide a use from the search.
		IEnumerable<Project> searched = SolutionChange.AffectedProjects(workspace.Solution, [declaring.Id])
			.Select(project => workspace.Solution.GetProject(project)!);
		IReadOnlyList<UnknownProject> broken = await CompileErrors.FindAsync(workspace, searched, cancellationToken).ConfigureAwait(false);

		List<string> warnings = [];
		if (IsVisibleOutside(symbol))
		{
			warnings.Add("The symbol is public, so code outside the solution may use it.");
		}
		else if (NamesOutsideFriend(symbol, workspace.Solution))
		{
			warnings.Add("The assembly shows its internals to an assembly outside the solution, which may use the symbol.");
		}

		string previewId = change.GetPreviewId(root);
		RefactoringStatus status = RefactoringStatus.Previewed;
		string? detail = null;
		if (request.Apply)
		{
			if (request.ExpectedPreviewId is not null && request.ExpectedPreviewId != previewId)
			{
				status = RefactoringStatus.Refused;
				detail = "The change is not the one of the preview any more; nothing was written.";
			}
			else if (await change.WriteAsync(cancellationToken).ConfigureAwait(false) is { } problem)
			{
				status = RefactoringStatus.Refused;
				detail = problem;
			}
			else
			{
				status = RefactoringStatus.Applied;
			}
		}

		RefactoringReport report = Report(request, root, workspace, status, detail, broken, warnings) with
		{
			Symbol = id,
			PreviewId = previewId,
			Notes = [.. notes.Distinct().Take(request.MaxResults)],
		};
		return AddFiles(report, change, request.MaxResults);
	}

	private static RefactoringReport AddFiles(RefactoringReport report, SolutionChange change, int maxResults)
	{
		int left = maxResults;
		int omitted = 0;
		List<ChangedSource> files = [];
		foreach (FileChange file in change.Files.Take(maxResults))
		{
			IReadOnlyList<LineEdit> edits = SolutionChange.Describe(file);
			LineEdit[] kept = [.. edits.Take(left)];
			left -= kept.Length;
			omitted += edits.Count - kept.Length;
			files.Add(new ChangedSource(file.Path, kept));
		}

		return report with { Files = files, OmittedFiles = change.Files.Count - files.Count, OmittedEdits = omitted };
	}

	private static RefactoringReport Report(
		RefactoringRequest request,
		string root,
		LoadedWorkspace workspace,
		RefactoringStatus status,
		string? detail,
		IReadOnlyList<UnknownProject>? broken = null,
		List<string>? warnings = null)
	{
		UnknownProject[] unknown =
		[
			.. workspace.UnknownProjects.Concat(broken ?? []).OrderBy(static project => project.Path, SolutionLoader.PathComparer),
		];
		bool complete = workspace.IsComplete && unknown.Length == 0 && (warnings is null || warnings.Count == 0);
		string partial = workspace.WithCommands(PARTIAL);
		return new()
		{
			Status = status,
			IsComplete = complete,
			Detail = complete ? detail : detail is null ? partial : detail + " " + partial,
			WorkspaceRoot = root,
			Warnings = warnings ?? [],
			UnknownProjects = [.. unknown.Take(request.MaxResults)],
			OmittedUnknownProjects = Math.Max(0, unknown.Length - request.MaxResults),
			Failures = [.. workspace.Failures.Take(request.MaxResults)],
			OmittedFailures = Math.Max(0, workspace.Failures.Count - request.MaxResults),
		};
	}

	private static async Task<(ISymbol? Symbol, Project? Project)> ResolveAsync(Solution solution, string id, CancellationToken cancellationToken)
	{
		int separator = id.IndexOf('|', StringComparison.Ordinal);
		if (separator <= 0 || separator == id.Length - 1)
		{
			throw new ArgumentException($"'{id}' is not a symbol id.", nameof(id));
		}

		foreach (Project project in solution.Projects.Where(project => project.AssemblyName == id[..separator]))
		{
			Compilation? compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
			ISymbol? symbol = compilation is null
				? null
				: DocumentationCommentId.GetSymbolsForDeclarationId(id[(separator + 1)..], compilation)
					.FirstOrDefault(candidate => SymbolEqualityComparer.Default.Equals(candidate.ContainingAssembly, compilation.Assembly));
			if (symbol is not null)
			{
				return (symbol, project);
			}
		}

		return (null, null);
	}

	private static bool IsVisibleOutside(ISymbol symbol)
	{
		for (ISymbol? current = symbol; current is not null and not INamespaceSymbol; current = current.ContainingSymbol)
		{
			if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal))
			{
				return false;
			}
		}

		return true;
	}

	private static bool NamesOutsideFriend(ISymbol symbol, Solution solution)
	{
		if (symbol.DeclaredAccessibility == Accessibility.Private)
		{
			return false;
		}

		HashSet<string> assemblies = new(solution.Projects.Select(static project => project.AssemblyName), StringComparer.OrdinalIgnoreCase);
		return symbol.ContainingAssembly.GetAttributes()
			.Where(static attribute => attribute.AttributeClass?.Name == nameof(InternalsVisibleToAttribute))
			.Select(static attribute => attribute.ConstructorArguments is [{ Value: string friend }] ? friend.Split(',')[0].Trim() : null)
			.Any(friend => friend is not null && !assemblies.Contains(friend));
	}
}
