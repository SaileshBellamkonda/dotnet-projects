// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.CodeTools;

/// <summary>
/// Inspects the syntax of the files the generator wrote, for the shape assertions that text matching cannot make reliably.
/// </summary>
internal static class GeneratedSyntax
{
	private const string GENERATED_FILE_SUFFIX = ".LocalizedLog.g.cs";
	private const string GENERATED_CODE_ATTRIBUTE = "GeneratedCodeAttribute";

	/// <summary>
	/// Finds the members of the generated types that do not carry <c>GeneratedCodeAttribute</c>.
	/// </summary>
	/// <remarks>
	/// The <c>partial</c> declarations that wrap the members are not members themselves; every other member of a wrapper must
	/// carry the attribute.
	/// </remarks>
	/// <param name="run">The run to inspect.</param>
	/// <returns>A description of each member without the attribute; empty when every member has it.</returns>
	public static IReadOnlyList<string> MembersWithoutGeneratedCodeAttribute(GeneratorRun run)
	{
		ArgumentNullException.ThrowIfNull(run);

		List<string> missing = [];

		foreach (SyntaxTree tree in GeneratedTrees(run))
		{
			foreach (MemberDeclarationSyntax member in tree.GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>())
			{
				if (IsWrapper(member) || member.Parent is not TypeDeclarationSyntax parent || !IsWrapper(parent))
				{
					continue;
				}

				bool hasAttribute = member.AttributeLists
					.SelectMany(list => list.Attributes)
					.Any(attribute => attribute.Name.ToString().EndsWith(GENERATED_CODE_ATTRIBUTE, StringComparison.Ordinal));

				if (!hasAttribute)
				{
					missing.Add(System.IO.Path.GetFileName(tree.FilePath) + ": " + member.Kind() + " " + FirstLine(member));
				}
			}
		}

		return missing;
	}

	/// <summary>
	/// Finds the methods and nested types of the generated wrappers that do not carry an attribute.
	/// </summary>
	/// <remarks>
	/// Fields, constructors, properties and the members of a nested type are not looked at: the attribute is valid on types and
	/// methods and a type's attribute covers its members, so the fields keep <c>GeneratedCodeAttribute</c> alone.
	/// </remarks>
	/// <param name="run">The run to inspect.</param>
	/// <param name="attributeName">The attribute name as written, with or without <c>Attribute</c> and the namespace; the match is on the end of the written name.</param>
	/// <returns>A description of each method or type without the attribute; empty when all have it.</returns>
	public static IReadOnlyList<string> MethodsAndTypesWithoutAttribute(GeneratorRun run, string attributeName)
	{
		ArgumentNullException.ThrowIfNull(run);
		ArgumentException.ThrowIfNullOrEmpty(attributeName);

		List<string> missing = [];

		foreach (SyntaxTree tree in GeneratedTrees(run))
		{
			foreach (MemberDeclarationSyntax member in tree.GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>())
			{
				if (IsWrapper(member) || member.Parent is not TypeDeclarationSyntax parent || !IsWrapper(parent) || member is not (MethodDeclarationSyntax or TypeDeclarationSyntax))
				{
					continue;
				}

				bool hasAttribute = member.AttributeLists
					.SelectMany(list => list.Attributes)
					.Any(attribute => attribute.Name.ToString().EndsWith(attributeName, StringComparison.Ordinal));

				if (!hasAttribute)
				{
					missing.Add(System.IO.Path.GetFileName(tree.FilePath) + ": " + member.Kind() + " " + FirstLine(member));
				}
			}
		}

		return missing;
	}

	/// <summary>
	/// Finds the fields of the generated wrappers that carry an attribute.
	/// </summary>
	/// <param name="run">The run to inspect.</param>
	/// <param name="attributeName">The attribute name as written; the match is on the end of the written name.</param>
	/// <returns>A description of each field with the attribute.</returns>
	public static IReadOnlyList<string> FieldsWithAttribute(GeneratorRun run, string attributeName)
	{
		ArgumentNullException.ThrowIfNull(run);
		ArgumentException.ThrowIfNullOrEmpty(attributeName);

		return
		[
			.. GeneratedTrees(run).SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>()
				.Where(field => field.AttributeLists.SelectMany(list => list.Attributes).Any(attribute => attribute.Name.ToString().EndsWith(attributeName, StringComparison.Ordinal)))
				.Select(field => System.IO.Path.GetFileName(tree.FilePath) + ": " + FirstLine(field))),
		];
	}

	/// <summary>
	/// Finds the places where a generated file names a namespace or a type that it does not declare without writing
	/// <c>global::</c> in front of it.
	/// </summary>
	/// <param name="run">The run to inspect.</param>
	/// <returns>A description of each unqualified reference; empty when every reference is qualified.</returns>
	public static IReadOnlyList<string> UnqualifiedReferences(GeneratorRun run)
	{
		ArgumentNullException.ThrowIfNull(run);

		List<string> found = [];

		foreach (SyntaxTree tree in GeneratedTrees(run))
		{
			SemanticModel model = run.OutputCompilation.GetSemanticModel(tree);

			foreach (IdentifierNameSyntax name in tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>())
			{
				if (IsContinuation(name) || name.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Any(declaration => declaration.Name.Span.Contains(name.Span)))
				{
					continue;
				}

				ISymbol? symbol = model.GetSymbolInfo(name).Symbol;

				bool isNamespace = symbol is INamespaceSymbol;
				bool isForeignType = symbol is INamedTypeSymbol type && !type.DeclaringSyntaxReferences.Any(reference => reference.SyntaxTree == tree);

				if (isNamespace || isForeignType)
				{
					MemberDeclarationSyntax? owner = name.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault();
					found.Add(System.IO.Path.GetFileName(tree.FilePath) + ": " + name.Identifier.Text + " in " + (owner is null ? "the file header" : FirstLine(owner)));
				}
			}
		}

		return found;
	}

	/// <summary>
	/// Counts the syntax errors of the generated files, which are reported even when the output compiles.
	/// </summary>
	/// <param name="run">The run to inspect.</param>
	/// <returns>The number of syntax errors.</returns>
	public static int SyntaxErrors(GeneratorRun run)
	{
		ArgumentNullException.ThrowIfNull(run);

		return GeneratedTrees(run).Sum(tree => tree.GetDiagnostics().Count(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
	}

	private static IEnumerable<SyntaxTree> GeneratedTrees(GeneratorRun run)
		=> run.OutputCompilation.SyntaxTrees.Where(tree => tree.FilePath.EndsWith(GENERATED_FILE_SUFFIX, StringComparison.Ordinal));

	private static bool IsWrapper(MemberDeclarationSyntax member)
		=> member is TypeDeclarationSyntax type
			&& type.AttributeLists.Count == 0
			&& type.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PartialKeyword));

	private static bool IsContinuation(IdentifierNameSyntax name)
		=> name.Parent switch
		{
			QualifiedNameSyntax qualified => qualified.Right == name,
			MemberAccessExpressionSyntax access => access.Name == name,
			AliasQualifiedNameSyntax => true,
			NameColonSyntax => true,
			_ => false,
		};

	private static string FirstLine(SyntaxNode node)
		=> node.ToString().Split('\n')[0].Trim();
}
