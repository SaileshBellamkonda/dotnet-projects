// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;
using System.Composition;
using System.Globalization;

using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Formatting;

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Adds the effects <c>GBAG001</c> reports as missing to the declaration that governs the use, keeping what it lists.
/// </summary>
/// <remarks>It is only loaded by an editor or a fixing tool, which provides the workspace assemblies the compiler does not.</remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(AddMissingEffectCodeFixProvider))]
[Shared]
internal sealed class AddMissingEffectCodeFixProvider : CodeFixProvider
{
	/// <summary>
	/// The key under which the fixes of one run belong together.
	/// </summary>
	public const string EQUIVALENCE_KEY = "AddMissingEffect";

	/// <summary>
	/// Gets the diagnostics this provider fixes.
	/// </summary>
	/// <value>The id <c>GBAG001</c>.</value>
	public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create(DiagnosticDescriptors.UndeclaredEffect.Id);

	/// <summary>
	/// Gets the provider that fixes many diagnostics at once.
	/// </summary>
	/// <returns>A provider that merges the kinds missing from one declaration.</returns>
	public override FixAllProvider GetFixAllProvider() => new AddMissingEffectFixAllProvider();

	/// <summary>
	/// Offers the fix for a diagnostic whose declaration is in source.
	/// </summary>
	/// <param name="context">The code fix context.</param>
	/// <returns>A completed <see cref="Task"/>.</returns>
	public override Task RegisterCodeFixesAsync(CodeFixContext context)
	{
		Solution solution = context.Document.Project.Solution;

		foreach (Diagnostic diagnostic in context.Diagnostics)
		{
			if (diagnostic.AdditionalLocations.Count == 0)
			{
				continue;
			}

			context.RegisterCodeFix(
				CodeAction.Create(
					"Add " + MissingKinds(diagnostic) + " to the effect declaration",
					cancellationToken => AddAsync(solution, [diagnostic], cancellationToken),
					EQUIVALENCE_KEY),
				diagnostic);
		}

		return Task.CompletedTask;
	}

	/// <summary>
	/// Adds the missing kinds of several diagnostics, once per declaration.
	/// </summary>
	/// <param name="solution">The solution the diagnostics were reported in.</param>
	/// <param name="diagnostics">The diagnostics.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the changed solution.</returns>
	public static async Task<Solution> AddAsync(Solution solution, IEnumerable<Diagnostic> diagnostics, CancellationToken cancellationToken = default)
	{
		Dictionary<Location, DeclaredEffects> declarations = [];

		foreach (Diagnostic diagnostic in diagnostics)
		{
			if (diagnostic.AdditionalLocations.Count == 0)
			{
				continue;
			}

			Location declaration = diagnostic.AdditionalLocations[0];
			declarations.TryGetValue(declaration, out DeclaredEffects missing);
			declarations[declaration] = missing | MissingKinds(diagnostic);
		}

		// The documents are looked up before any change, while the locations still belong to their trees.
		List<IGrouping<DocumentId?, KeyValuePair<Location, DeclaredEffects>>> documents =
			[.. declarations.GroupBy(pair => solution.GetDocumentId(pair.Key.SourceTree))];
		Solution changed = solution;

		foreach (IGrouping<DocumentId?, KeyValuePair<Location, DeclaredEffects>> document in documents)
		{
			if (document.Key is not { } id)
			{
				continue;
			}

			DocumentEditor editor = await DocumentEditor.CreateAsync(changed.GetDocument(id)!, cancellationToken).ConfigureAwait(false);

			foreach (KeyValuePair<Location, DeclaredEffects> pair in document)
			{
				Edit(editor, pair.Key, pair.Value, cancellationToken);
			}

			changed = changed.WithDocumentSyntaxRoot(id, editor.GetChangedRoot());
		}

		return changed;
	}

	private static DeclaredEffects MissingKinds(Diagnostic diagnostic)
		=> diagnostic.Properties.TryGetValue(EffectAnalyzer.MISSING_PROPERTY, out string? value)
			&& int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int kinds)
				? (DeclaredEffects)kinds
				: DeclaredEffects.None;

	private static void Edit(DocumentEditor editor, Location declaration, DeclaredEffects missing, CancellationToken cancellationToken)
	{
		if (editor.OriginalRoot.FindNode(declaration.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<AttributeSyntax>()
				is not { ArgumentList.Arguments.Count: 1 } attribute
			|| editor.SemanticModel.GetSymbolInfo(attribute, cancellationToken).Symbol is not IMethodSymbol { Parameters.Length: 1 } constructor)
		{
			return;
		}

		ExpressionSyntax written = attribute.ArgumentList.Arguments[0].Expression;
		DeclaredEffects listed = editor.SemanticModel.GetConstantValue(written, cancellationToken).Value is int value
			? (DeclaredEffects)value
			: DeclaredEffects.None;

		// A declaration that lists nothing is replaced, so that no 'None |' is left behind.
		SyntaxNode? expression = listed == DeclaredEffects.None ? null : written;
		SyntaxGenerator generator = editor.Generator;

		foreach (DeclaredEffects kind in (DeclaredEffects[])Enum.GetValues(typeof(DeclaredEffects)))
		{
			if ((missing & ~listed & kind) == DeclaredEffects.None)
			{
				continue;
			}

			SyntaxNode member = generator.MemberAccessExpression(generator.TypeExpression(constructor.Parameters[0].Type), kind.ToString());
			expression = expression is null ? member : generator.BitwiseOrExpression(expression, member);
		}

		if (expression is not null && expression != written)
		{
			editor.ReplaceNode(written, expression.WithTriviaFrom(written).WithAdditionalAnnotations(Formatter.Annotation));
		}
	}
}
