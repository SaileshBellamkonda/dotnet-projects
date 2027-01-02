// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Changes the parameters of a method, of its family and of every call, and refuses what it cannot rewrite safely.
/// </summary>
internal sealed class SignatureRewriter
{
	private const string TARGET = "agentdotnet-target";

	private const string CALL = "agentdotnet-call";

	private const string KEEPS = "agentdotnet-keeps";

	private readonly Solution _solution;

	private readonly IReadOnlyList<ParameterEntry> _entries;

	private readonly SyntaxAnnotation _target = new(TARGET);

	// What to do with each node of each document.
	private readonly Dictionary<DocumentId, Dictionary<SyntaxNode, Func<SyntaxNode, SyntaxNode>>> _edits = [];

	private readonly List<string> _notes = [];

	private int[] _ordinals = [];

	private SignatureRewriter(Solution solution, IReadOnlyList<ParameterEntry> entries)
	{
		_solution = solution;
		_entries = entries;
	}

	/// <summary>
	/// Gets the solution with the new parameters, or says why they cannot be made.
	/// </summary>
	public static async Task<(Solution? Changed, IReadOnlyList<string> Notes, string? Refusal)> RewriteAsync(
		Solution solution,
		ISymbol symbol,
		string parameters,
		CancellationToken cancellationToken)
	{
		(IReadOnlyList<ParameterEntry> entries, string? refusal) = ParameterSpecification.Parse(parameters);
		if (refusal is not null)
		{
			return (null, [], refusal);
		}

		SignatureRewriter rewriter = new(solution, entries);
		refusal = await rewriter.PlanAsync(symbol, cancellationToken).ConfigureAwait(false);
		if (refusal is not null)
		{
			return (null, [], refusal);
		}

		Solution changed = await rewriter.ApplyAsync(cancellationToken).ConfigureAwait(false);
		refusal = await rewriter.FindReboundAsync(changed, cancellationToken).ConfigureAwait(false);
		return refusal is null ? (changed, rewriter._notes, null) : (null, [], refusal);
	}

	private async Task<string?> PlanAsync(ISymbol symbol, CancellationToken cancellationToken)
	{
		if (symbol is not IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation } method)
		{
			return "Only the parameters of an ordinary method can be changed.";
		}

		if (method.Name is "Add" or "Deconstruct" or "GetEnumerator" or "GetAwaiter")
		{
			return $"The compiler calls '{method.Name}' in code that does not name it, which cannot be rewritten.";
		}

		if (await MethodFamily.FindAsync(method, _solution, cancellationToken).ConfigureAwait(false) is not { } family)
		{
			return "It overrides or implements a member outside the solution.";
		}

		List<int> ordinals = [];
		foreach (ParameterEntry entry in _entries)
		{
			int ordinal = entry.Added is null ? method.Parameters.FirstOrDefault(parameter => parameter.Name == entry.Name)?.Ordinal ?? -1 : -1;
			if (entry.Added is null && ordinal < 0)
			{
				return $"'{method.Name}' has no parameter '{entry.Name}'.";
			}

			ordinals.Add(ordinal);
		}

		_ordinals = [.. ordinals];
		if (ordinals.SequenceEqual(Enumerable.Range(0, method.Parameters.Length)))
		{
			return "Nothing would change.";
		}

		if (method.IsExtensionMethod && (ordinals.Count == 0 || ordinals[0] != 0))
		{
			return "The first parameter of an extension method has to stay first.";
		}

		IMethodSymbol[] methods = [.. family.OfType<IMethodSymbol>()];
		foreach (IMethodSymbol member in methods)
		{
			foreach (IMethodSymbol part in new[] { member, member.PartialDefinitionPart, member.PartialImplementationPart }.OfType<IMethodSymbol>())
			{
				if (await PlanDeclarationsAsync(part, cancellationToken).ConfigureAwait(false) is { } refusal)
				{
					return refusal;
				}
			}
		}

		HashSet<(DocumentId, int)> seen = [];
		foreach (IMethodSymbol member in methods)
		{
			foreach (ReferenceLocation location in await FindReferencesAsync(member, cancellationToken).ConfigureAwait(false))
			{
				if (seen.Add((location.Document.Id, location.Location.SourceSpan.Start))
					&& await PlanUseAsync(location, cancellationToken).ConfigureAwait(false) is { } refusal)
				{
					return refusal;
				}
			}
		}

		await MarkOtherUsesAsync(methods, cancellationToken).ConfigureAwait(false);
		return null;
	}

	private async Task<string?> PlanDeclarationsAsync(IMethodSymbol method, CancellationToken cancellationToken)
	{
		if (method.IsExtern || method.ContainingType.Name.Length == 0)
		{
			return $"'{method.ToDisplayString()}' is extern or a member of an extension block, which cannot be rewritten.";
		}

		foreach (SyntaxReference reference in method.DeclaringSyntaxReferences)
		{
			if (await reference.GetSyntaxAsync(cancellationToken).ConfigureAwait(false) is not MethodDeclarationSyntax declaration
				|| _solution.GetDocument(reference.SyntaxTree) is not { } document)
			{
				return $"'{method.ToDisplayString()}' has a declaration that cannot be rewritten.";
			}

			// A document of the solution that holds a declaration has a semantic model.
			SemanticModel model = (await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;
			foreach (IdentifierNameSyntax name in declaration.DescendantNodes().OfType<IdentifierNameSyntax>())
			{
				if (model.GetSymbolInfo(name, cancellationToken).Symbol is IParameterSymbol used
					&& SymbolEqualityComparer.Default.Equals(used.ContainingSymbol, model.GetDeclaredSymbol(declaration, cancellationToken))
					&& !_ordinals.Contains(used.Ordinal))
				{
					return $"The removed parameter '{used.Name}' is used in {Place(declaration)}.";
				}

				bool member = name.Parent is MemberAccessExpressionSyntax access && access.Name == name;
				if (!member && _entries.Any(entry => entry.Added is not null && entry.Name == name.Identifier.ValueText))
				{
					return $"The new parameter '{name.Identifier.ValueText}' would take over a name that {Place(declaration)} already uses.";
				}
			}

			if (declaration.GetLeadingTrivia().ToFullString().Contains("<param", StringComparison.Ordinal))
			{
				_notes.Add($"Update the parameter documentation at {Place(declaration)}.");
			}

			Add(document.Id, declaration, current =>
			{
				MethodDeclarationSyntax changing = (MethodDeclarationSyntax)current;
				SeparatedSyntaxList<ParameterSyntax> old = changing.ParameterList.Parameters;
				ParameterSyntax[] wanted = [.. _entries.Select((entry, index) => entry.Added ?? old[_ordinals[index]])];
				return changing
					.WithParameterList(changing.ParameterList.WithParameters(CallRewrite.Arrange(old, wanted)))
					.WithAdditionalAnnotations(_target);
			});
		}

		return null;
	}

	private async Task<string?> PlanUseAsync(ReferenceLocation location, CancellationToken cancellationToken)
	{
		// The documents are C#, so they have a syntax root and a semantic model.
		SyntaxNode root = (await location.Document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
		SyntaxNode node = root.FindNode(location.Location.SourceSpan, findInsideTrivia: true, getInnermostNodeForTie: true);
		string place = Place(node);
		if (node.AncestorsAndSelf().OfType<CrefSyntax>().FirstOrDefault() is { } cref)
		{
			if (cref.DescendantNodesAndSelf().OfType<CrefParameterListSyntax>().Any())
			{
				_notes.Add($"A documentation comment names the old parameters at {place}.");
			}

			return null;
		}

		if (location.IsImplicit || node is not SimpleNameSyntax name)
		{
			return $"The method is used implicitly at {place}.";
		}

		if (name.Ancestors().OfType<InvocationExpressionSyntax>()
			.Any(static outer => outer.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" }))
		{
			return null;
		}

		ExpressionSyntax used = name.Parent switch
		{
			MemberAccessExpressionSyntax access when access.Name == name => access,
			MemberBindingExpressionSyntax binding when binding.Name == name => binding,
			_ => name,
		};
		if (used.Parent is not InvocationExpressionSyntax call || call.Expression != used)
		{
			return $"The method is used as a method group at {place}.";
		}

		SemanticModel model = (await location.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;
		if (IsInExpressionTree(call, model, cancellationToken))
		{
			return $"The method is called in an expression tree at {place}.";
		}

		if (model.GetSymbolInfo(call, cancellationToken).Symbol is not IMethodSymbol bound)
		{
			return $"The call at {place} does not bind to one method.";
		}

		(IReadOnlyList<ArgumentSlot> slots, string? refusal) = CallRewrite.Plan(call, bound, _entries, _ordinals, model, cancellationToken);
		if (refusal is not null)
		{
			return $"The call at {place} cannot be rewritten: {refusal}.";
		}

		Add(location.Document.Id, call, current => CallRewrite.Apply((InvocationExpressionSyntax)current, slots)
			.WithAdditionalAnnotations(new SyntaxAnnotation(CALL)));
		return null;
	}

	// A use of another method of the same name may bind to a changed one afterwards, without an error: an overload, one of a
	// derived type or an extension. So each such name is marked with the method it binds to.
	private async Task MarkOtherUsesAsync(IReadOnlyList<IMethodSymbol> family, CancellationToken cancellationToken)
	{
		HashSet<string> names = new(
			family.Select(static member => member.ExplicitInterfaceImplementations is [var face, ..] ? face.Name : member.Name),
			StringComparer.Ordinal);
		HashSet<string> own = new(family.Select(static member => Identify(member)), StringComparer.Ordinal);
		IEnumerable<ProjectId> declaring = family
			.SelectMany(static member => member.DeclaringSyntaxReferences)
			.Select(reference => _solution.GetDocument(reference.SyntaxTree)?.Project.Id)
			.OfType<ProjectId>();
		foreach (Document document in SolutionChange.AffectedProjects(_solution, declaring).SelectMany(id => _solution.GetProject(id)!.Documents))
		{
			if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
			{
				continue;
			}

			SimpleNameSyntax[] uses = [.. root.DescendantNodes().OfType<SimpleNameSyntax>().Where(name => names.Contains(name.Identifier.ValueText))];
			if (uses.Length == 0 || await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model)
			{
				continue;
			}

			foreach (SimpleNameSyntax use in uses)
			{
				if (model.GetSymbolInfo(use, cancellationToken).Symbol is IMethodSymbol bound && Identify(bound) is var id && !own.Contains(id))
				{
					Add(document.Id, use, current => current.WithAdditionalAnnotations(new SyntaxAnnotation(KEEPS, id)));
				}
			}
		}
	}

	private static string Identify(IMethodSymbol method)
	{
		IMethodSymbol definition = (method.ReducedFrom ?? method).OriginalDefinition;

		// A local function has no documentation id.
		return definition.GetDocumentationCommentId() ?? definition.ToDisplayString();
	}

	private async Task<IReadOnlyList<ReferenceLocation>> FindReferencesAsync(ISymbol symbol, CancellationToken cancellationToken)
	{
		IEnumerable<ReferencedSymbol> found = await SymbolFinder.FindReferencesAsync(symbol, _solution, cancellationToken).ConfigureAwait(false);

		// A source-generated document is written again from its source.
		return [.. found.SelectMany(static entry => entry.Locations)
			.Where(location => location.Location.IsInSource && _solution.GetDocument(location.Document.Id) is not null)];
	}

	private void Add(DocumentId document, SyntaxNode node, Func<SyntaxNode, SyntaxNode> edit)
	{
		if (!_edits.TryGetValue(document, out Dictionary<SyntaxNode, Func<SyntaxNode, SyntaxNode>>? edits))
		{
			edits = [];
			_edits.Add(document, edits);
		}

		_ = edits.TryAdd(node, edit);
	}

	private async Task<Solution> ApplyAsync(CancellationToken cancellationToken)
	{
		Solution changed = _solution;
		foreach ((DocumentId id, Dictionary<SyntaxNode, Func<SyntaxNode, SyntaxNode>> edits) in _edits)
		{
			// Every edit was planned on a document of this solution.
			SyntaxNode root = (await _solution.GetDocument(id)!.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
			changed = changed.WithDocumentSyntaxRoot(id, root.ReplaceNodes(edits.Keys, (original, rewritten) => edits[original](rewritten)));
		}

		return changed;
	}

	private async Task<string?> FindReboundAsync(Solution changed, CancellationToken cancellationToken)
	{
		foreach (DocumentId id in _edits.Keys)
		{
			// Replacing nodes removes no document.
			Document document = changed.GetDocument(id)!;
			SyntaxNode root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
			SemanticModel model = (await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;
			foreach (SyntaxNode node in root.DescendantNodes()
				.Where(static node => node.HasAnnotations(CALL) || node.HasAnnotations(KEEPS)))
			{
				// A call that no longer binds is a compile error, which is reported with its message.
				if (model.GetSymbolInfo(node, cancellationToken).Symbol is not IMethodSymbol bound)
				{
					continue;
				}

				IMethodSymbol definition = (bound.ReducedFrom ?? bound).OriginalDefinition;
				bool kept = node.HasAnnotations(CALL)
					? definition.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax(cancellationToken).HasAnnotation(_target))
					: node.GetAnnotations(KEEPS).Any(annotation => annotation.Data == Identify(bound));
				if (!kept)
				{
					return $"A call at {Place(node)} would then call '{definition.ToDisplayString()}' instead.";
				}
			}
		}

		return null;
	}

	private static bool IsInExpressionTree(SyntaxNode call, SemanticModel model, CancellationToken cancellationToken)
	{
		foreach (SyntaxNode ancestor in call.Ancestors())
		{
			if (ancestor is AnonymousFunctionExpressionSyntax lambda)
			{
				for (ITypeSymbol? type = model.GetTypeInfo(lambda, cancellationToken).ConvertedType; type is not null; type = type.BaseType)
				{
					if (type.Name == "LambdaExpression" && type.ContainingNamespace.ToDisplayString() == "System.Linq.Expressions")
					{
						return true;
					}
				}
			}

			// The clauses of a query over an IQueryable become expression trees.
			if (ancestor is QueryExpressionSyntax query
				&& model.GetTypeInfo(query.FromClause.Expression, cancellationToken).Type is { } source
				&& source.AllInterfaces.Append(source).Any(static face => face.Name == "IQueryable"))
			{
				return true;
			}
		}

		return false;
	}

	private static string Place(SyntaxNode node)
	{
		FileLinePositionSpan span = node.GetLocation().GetLineSpan();
		return string.Create(CultureInfo.InvariantCulture, $"{span.Path}:{span.StartLinePosition.Line + 1}");
	}
}
