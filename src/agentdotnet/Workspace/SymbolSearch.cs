// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Finds the types and members of a loaded solution and their references.
/// </summary>
/// <remarks>
/// References that no compiler sees, such as by reflection or by name in a configuration, are not found.
/// </remarks>
public sealed class SymbolSearch
{
	private const int DEFAULT_MAX_RESULTS = 100;

	private const char ID_SEPARATOR = '|';

	private readonly LoadedWorkspace _workspace;

	/// <summary>
	/// Initializes a search over a loaded solution.
	/// </summary>
	/// <param name="workspace">The loaded solution, which stays owned by the caller.</param>
	public SymbolSearch(LoadedWorkspace workspace)
	{
		ArgumentNullException.ThrowIfNull(workspace);

		_workspace = workspace;
	}

	/// <summary>
	/// Finds the declared types and members of a name.
	/// </summary>
	/// <param name="name">
	/// A simple name, or one qualified by containing types and namespaces, such as <c>Type.Member</c>. Without type
	/// arguments and parameters; the case counts.
	/// </param>
	/// <param name="maxResults">The most symbols to return.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the matches.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is blank.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxResults"/> is not positive.</exception>
	public async Task<SymbolMatches> FindAsync(
		string name,
		int maxResults = DEFAULT_MAX_RESULTS,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxResults);

		IEnumerable<ISymbol> declarations = await SymbolFinder
			.FindSourceDeclarationsAsync(
				_workspace.Solution, name[(name.LastIndexOf('.') + 1)..], ignoreCase: false, SymbolFilter.TypeAndMember, cancellationToken)
			.ConfigureAwait(false);

		// A multi-targeted project declares its symbols once for each framework.
		List<FoundSymbol> found = [];
		bool leftOut = false;
		foreach (IGrouping<string, ISymbol> group in declarations
			.Where(symbol => IsNamed(symbol, name))
			.Select(static symbol => (Id: GetId(symbol), Symbol: symbol))
			.Where(static pair => pair.Id is not null)
			.GroupBy(static pair => pair.Id!, static pair => pair.Symbol, StringComparer.Ordinal)
			.OrderBy(static group => group.Key, StringComparer.Ordinal))
		{
			IReadOnlyList<SymbolLocation> all = Order(group.SelectMany(static symbol => symbol.Locations));
			IReadOnlyList<SymbolLocation> inside = [.. all.Where(location => _workspace.Contains(location.File))];
			leftOut |= inside.Count < all.Count;
			if (inside.Count > 0)
			{
				found.Add(new FoundSymbol(
					group.Key,
					group.First().ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat),
					group.First().Kind.ToString(),
					inside));
			}
		}

		return new SymbolMatches(
			[.. found.Take(maxResults)], Math.Max(0, found.Count - maxResults), _workspace.IsComplete && !leftOut);
	}

	/// <summary>
	/// Finds the references to one symbol.
	/// </summary>
	/// <param name="id">The <see cref="FoundSymbol.Id"/> of the symbol.</param>
	/// <param name="maxResults">The most references to return.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the references, or <see langword="null"/> when the loaded solution declares
	/// no symbol of that id.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is not a symbol id.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxResults"/> is not positive.</exception>
	public async Task<SymbolReferences?> FindReferencesAsync(
		string id,
		int maxResults = DEFAULT_MAX_RESULTS,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxResults);

		if (await CollectUsesAsync(id, cancellationToken).ConfigureAwait(false) is not { } uses)
		{
			return null;
		}

		IReadOnlyList<SymbolLocation> all = Order(uses.References.Select(static reference => reference.Location));
		IReadOnlyList<SymbolLocation> references = [.. all.Where(location => _workspace.Contains(location.File))];
		return new SymbolReferences(
			[.. references.Take(maxResults)],
			Math.Max(0, references.Count - maxResults),
			_workspace.IsComplete && references.Count == all.Count);
	}

	/// <summary>
	/// Gets the projects that declare the symbol of an id and every use of it, or <see langword="null"/> when none does.
	/// </summary>
	internal async Task<(IReadOnlyList<Project> Declaring, IReadOnlyList<ReferenceLocation> References)?> CollectUsesAsync(
		string id,
		CancellationToken cancellationToken)
	{
		int separator = id.IndexOf(ID_SEPARATOR, StringComparison.Ordinal);
		if (separator <= 0 || separator == id.Length - 1)
		{
			throw new ArgumentException($"'{id}' is not a symbol id.", nameof(id));
		}

		string assembly = id[..separator];
		string declaration = id[(separator + 1)..];
		List<Project> declaring = [];
		List<ReferenceLocation> references = [];
		foreach (Project project in _workspace.Solution.Projects.Where(project => project.AssemblyName == assembly))
		{
			Compilation? compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
			ISymbol? symbol = compilation is null
				? null
				: DocumentationCommentId.GetSymbolsForDeclarationId(declaration, compilation)
					.FirstOrDefault(candidate => SymbolEqualityComparer.Default.Equals(candidate.ContainingAssembly, compilation.Assembly));
			if (symbol is null)
			{
				continue;
			}

			declaring.Add(project);
			IEnumerable<ReferencedSymbol> referenced = await SymbolFinder
				.FindReferencesAsync(symbol, _workspace.Solution, cancellationToken)
				.ConfigureAwait(false);
			references.AddRange(referenced.SelectMany(static entry => entry.Locations));
		}

		return declaring.Count == 0 ? null : (declaring, references);
	}

	internal static string? GetId(ISymbol symbol) =>
		symbol.ContainingAssembly is { } assembly && DocumentationCommentId.CreateDeclarationId(symbol) is { } declaration
			? $"{assembly.Name}{ID_SEPARATOR}{declaration}"
			: null;

	private static bool IsNamed(ISymbol symbol, string name)
	{
		Stack<string> segments = new();
		for (ISymbol? current = symbol;
			current is not null && current is not INamespaceSymbol { IsGlobalNamespace: true };
			current = current.ContainingSymbol)
		{
			if (current is not (IModuleSymbol or IAssemblySymbol))
			{
				segments.Push(current.Name);
			}
		}

		string qualified = string.Join('.', segments);
		return qualified == name || qualified.EndsWith("." + name, StringComparison.Ordinal);
	}

	internal static IReadOnlyList<SymbolLocation> Order(IEnumerable<Location> locations) =>
	[
		.. locations
			.Where(static location => location.IsInSource)
			.Select(static location =>
			{
				FileLinePositionSpan span = location.GetLineSpan();
				return new SymbolLocation(span.Path, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1);
			})
			.Distinct()
			.OrderBy(static location => location.File, StringComparer.Ordinal)
			.ThenBy(static location => location.Line)
			.ThenBy(static location => location.Column),
	];
}
