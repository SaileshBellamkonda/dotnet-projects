// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

internal static partial class EngineSeamRules
{
	/// <summary>
	/// Lists the exported surface that the declarations of C# files say: the exported types (with their namespace) and the names of their exported members.
	/// </summary>
	/// <param name="files">The parsed files; the pieces of a partial type may be in different files.</param>
	/// <returns>
	/// The lines in ordinal order, each once: <c>Namespace.Type</c> for a type and <c>Namespace.Type.Member</c> for a member (<c>#ctor</c> for a constructor, <c>this[]</c> for an indexer, <c>operator +</c> for an operator,
	/// <c>implicit operator int</c> for a conversion; a generic type carries its arity, <c>Box`1</c>).
	/// </returns>
	/// <remarks>
	/// A type is exported when it is public, or public or protected inside an exported class that can be derived from; a member is exported when it is public, protected in a class that can be derived from, or declared in an exported
	/// interface without an access modifier, and every member of an exported enumeration is. The parameters of a positional record are members, with the constructor. Members that the compiler generates are not listed.
	/// </remarks>
	public static IReadOnlyList<string> ExportedSurface(IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		SortedSet<string> lines = new(StringComparer.Ordinal);

		foreach (CSharpSourceFile file in files)
		{
			foreach (ExportedDeclaration declaration in ExportedDeclarationsOf(file))
			{
				lines.Add(declaration.Line);
			}
		}

		return [.. lines];
	}

	/// <summary>
	/// Finds the public and protected signatures that name a type of an <c>Internal</c> namespace.
	/// </summary>
	/// <param name="files">The parsed files of one project, the ones that declare its <c>Internal</c> types included.</param>
	/// <returns>One line per member (or base list) and per name, in file and source order.</returns>
	/// <remarks>
	/// The names of the types that the files declare in a namespace with an <c>Internal</c> segment are collected first; a simple name in a signature that is one of them is a finding, and so is a qualified name that
	/// has an <c>Internal</c> segment before its last part, whether the type is declared in the files or not. Return types, parameters, property, field and event types, generic arguments, base types and constraints count;
	/// bodies and private or internal members do not.
	/// </remarks>
	public static List<string> FindInternalTypesInPublicSignatures(IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		CSharpSourceFile[] all = [.. files];
		HashSet<string> internalNames = new(all.SelectMany(static file => InternalNamespaceTypeNames(file)), StringComparer.Ordinal);
		List<string> violations = [];

		foreach (CSharpSourceFile file in all)
		{
			foreach (ExportedDeclaration declaration in ExportedDeclarationsOf(file))
			{
				foreach ((string label, IReadOnlyList<TypeSyntax> types) in declaration.Signatures)
				{
					violations.AddRange(NamedInternalTypes(types, internalNames).Select(name => $"{file.RelativePath}: {label} names the type {name} of an Internal namespace"));
				}
			}
		}

		return violations;
	}

	/// <summary>
	/// Finds the C# 14 extension blocks of C# files, whose members neither <see cref="ExportedSurface"/> nor <see cref="FindInternalTypesInPublicSignatures"/> reads.
	/// </summary>
	/// <param name="files">The parsed files of an assembly whose public surface is pinned.</param>
	/// <returns>One line per extension block, in the order of the files and then of the source, with the type that holds the block and its line; empty when the files hold none.</returns>
	/// <remarks>
	/// A public verb written inside such a block would be invisible to the pin and to the signature check, so an assembly under the pin may not declare one until the surface reading covers the members of the block. The syntax
	/// node is looked for, not the text, so a member, a type or an identifier that is only named <c>extension</c> is not a finding.
	/// </remarks>
	public static List<string> FindExtensionBlocks(IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		return
		[
			.. files.SelectMany(static file => file.Tree.GetRoot().DescendantNodes().OfType<ExtensionBlockDeclarationSyntax>()
				.Select(block => $"{file.RelativePath}: {QualifiedPrefixOf(block).TrimEnd('.')} declares an extension block at line {block.GetLocation().GetLineSpan().StartLinePosition.Line + 1}, which the surface pin and the signature check do not read")),
		];
	}

	private static IEnumerable<string> InternalNamespaceTypeNames(CSharpSourceFile file) =>
		file.Tree.GetRoot().DescendantNodes()
			.Where(static node => node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
			.Where(static node => NamespaceOf(node).Split('.').Contains(INTERNAL_SEGMENT, StringComparer.Ordinal))
			.Select(static node => node switch
			{
				BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
				_ => ((DelegateDeclarationSyntax)node).Identifier.ValueText,
			});

	private static List<string> NamedInternalTypes(IEnumerable<TypeSyntax> types, HashSet<string> internalNames)
	{
		List<string> names = [];

		foreach (SimpleNameSyntax name in types.SelectMany(static type => type.DescendantNodesAndSelf().OfType<SimpleNameSyntax>()))
		{
			string found;

			if (internalNames.Contains(name.Identifier.ValueText))
			{
				found = name.Identifier.ValueText;
			}
			else if (name.Parent is QualifiedNameSyntax qualified
				&& ReferenceEquals(qualified.Right, name)
				&& qualified.Left.ToString().Split('.').Contains(INTERNAL_SEGMENT, StringComparer.Ordinal))
			{
				found = qualified.ToString();
			}
			else
			{
				continue;
			}

			if (!names.Contains(found, StringComparer.Ordinal))
			{
				names.Add(found);
			}
		}

		return names;
	}

	private static string NamespaceOf(SyntaxNode node) =>
		string.Join('.', node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(static declaration => declaration.Name.ToString()));

	private static IEnumerable<ExportedDeclaration> ExportedDeclarationsOf(CSharpSourceFile file) =>
		file.Tree.GetCompilationUnitRoot().Members.SelectMany(member => ExportedDeclarationsIn(member, derivable: false));

	private static string NamespacePrefixOf(SyntaxNode node)
	{
		string name = NamespaceOf(node);

		return name.Length == 0 ? string.Empty : name + ".";
	}

	// The text before the name of a type: its namespace for a type of a namespace, the name of the type that holds it for a nested type.
	private static string QualifiedPrefixOf(MemberDeclarationSyntax type) =>
		type.Parent is BaseTypeDeclarationSyntax parent
			? QualifiedPrefixOf(parent) + TypeNameOf(parent.Identifier, (parent as TypeDeclarationSyntax)?.TypeParameterList) + "."
			: NamespacePrefixOf(type);

	// Walks a member of a namespace, or a nested type of an exported type: yields the declarations that are exported, in source order.
	private static IEnumerable<ExportedDeclaration> ExportedDeclarationsIn(MemberDeclarationSyntax member, bool derivable)
	{
		switch (member)
		{
			case BaseNamespaceDeclarationSyntax @namespace:
				foreach (ExportedDeclaration declaration in @namespace.Members.SelectMany(inner => ExportedDeclarationsIn(inner, derivable)))
				{
					yield return declaration;
				}

				break;

			case DelegateDeclarationSyntax @delegate when IsTypeExported(@delegate.Modifiers, derivable, IsTopLevel(@delegate)):
				string delegateName = QualifiedPrefixOf(@delegate) + TypeNameOf(@delegate.Identifier, @delegate.TypeParameterList);
				yield return new ExportedDeclaration(delegateName, [Signature(delegateName, [@delegate.ReturnType, .. ParameterTypes(@delegate.ParameterList), .. ConstraintTypes(@delegate.ConstraintClauses)])]);
				break;

			case BaseTypeDeclarationSyntax type when IsTypeExported(type.Modifiers, derivable, IsTopLevel(type)):
				foreach (ExportedDeclaration declaration in ExportedTypeDeclarations(type))
				{
					yield return declaration;
				}

				break;
		}
	}

	private static IEnumerable<ExportedDeclaration> ExportedTypeDeclarations(BaseTypeDeclarationSyntax type)
	{
		TypeDeclarationSyntax? declared = type as TypeDeclarationSyntax;
		string name = QualifiedPrefixOf(type) + TypeNameOf(type.Identifier, declared?.TypeParameterList);
		bool derivable = (type.IsKind(SyntaxKind.ClassDeclaration) || type.IsKind(SyntaxKind.RecordDeclaration))
			&& !type.Modifiers.Any(SyntaxKind.SealedKeyword)
			&& !type.Modifiers.Any(SyntaxKind.StaticKeyword);
		List<TypeSyntax> baseTypes = [.. (type.BaseList is { } baseList ? baseList.Types.Select(static baseType => baseType.Type) : []), .. ConstraintTypes(declared?.ConstraintClauses ?? default)];

		yield return new ExportedDeclaration(name, [Signature($"{name} (base types)", baseTypes)]);

		if (type is RecordDeclarationSyntax { ParameterList: { } recordParameters })
		{
			yield return new ExportedDeclaration($"{name}.{CONSTRUCTOR_NAME}", [Signature($"{name}.{CONSTRUCTOR_NAME}", ParameterTypes(recordParameters))]);

			foreach (ParameterSyntax parameter in recordParameters.Parameters)
			{
				yield return new ExportedDeclaration($"{name}.{parameter.Identifier.ValueText}", [Signature($"{name}.{parameter.Identifier.ValueText}", new[] { parameter.Type }.OfType<TypeSyntax>())]);
			}
		}

		if (type is EnumDeclarationSyntax enumeration)
		{
			foreach (EnumMemberDeclarationSyntax enumMember in enumeration.Members)
			{
				yield return new ExportedDeclaration($"{name}.{enumMember.Identifier.ValueText}", []);
			}

			yield break;
		}

		foreach (MemberDeclarationSyntax member in declared?.Members ?? default)
		{
			if (member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
			{
				foreach (ExportedDeclaration nested in ExportedDeclarationsIn(member, derivable))
				{
					yield return nested;
				}

				continue;
			}

			foreach ((string memberName, IEnumerable<TypeSyntax> types) in MembersOf(member))
			{
				if (IsMemberExported(ModifiersOf(member), type is InterfaceDeclarationSyntax, derivable))
				{
					yield return new ExportedDeclaration($"{name}.{memberName}", [Signature($"{name}.{memberName}", types)]);
				}
			}
		}
	}

	// The members that a member declaration holds: each name with the types of its signature.
	private static IEnumerable<(string Name, IEnumerable<TypeSyntax> Types)> MembersOf(MemberDeclarationSyntax member)
	{
		switch (member)
		{
			case MethodDeclarationSyntax method:
				yield return (method.Identifier.ValueText, [method.ReturnType, .. ParameterTypes(method.ParameterList), .. ConstraintTypes(method.ConstraintClauses)]);
				break;
			case ConstructorDeclarationSyntax constructor when !constructor.Modifiers.Any(SyntaxKind.StaticKeyword):
				yield return (CONSTRUCTOR_NAME, ParameterTypes(constructor.ParameterList));
				break;
			case PropertyDeclarationSyntax property:
				yield return (property.Identifier.ValueText, [property.Type]);
				break;
			case IndexerDeclarationSyntax indexer:
				yield return ("this[]", [indexer.Type, .. ParameterTypes(indexer.ParameterList)]);
				break;
			case FieldDeclarationSyntax field:
				foreach (VariableDeclaratorSyntax variable in field.Declaration.Variables)
				{
					yield return (variable.Identifier.ValueText, [field.Declaration.Type]);
				}

				break;
			case EventFieldDeclarationSyntax eventField:
				foreach (VariableDeclaratorSyntax variable in eventField.Declaration.Variables)
				{
					yield return (variable.Identifier.ValueText, [eventField.Declaration.Type]);
				}

				break;
			case EventDeclarationSyntax eventDeclaration:
				yield return (eventDeclaration.Identifier.ValueText, [eventDeclaration.Type]);
				break;
			case OperatorDeclarationSyntax @operator:
				yield return ($"operator {@operator.OperatorToken.Text}", [@operator.ReturnType, .. ParameterTypes(@operator.ParameterList)]);
				break;
			case ConversionOperatorDeclarationSyntax conversion:
				yield return ($"{conversion.ImplicitOrExplicitKeyword.Text} operator {conversion.Type}", [conversion.Type, .. ParameterTypes(conversion.ParameterList)]);
				break;
		}
	}

	private static SyntaxTokenList ModifiersOf(MemberDeclarationSyntax member) => member switch
	{
		BaseMethodDeclarationSyntax method => method.Modifiers,
		BasePropertyDeclarationSyntax property => property.Modifiers,
		BaseFieldDeclarationSyntax field => field.Modifiers,
		_ => default,
	};

	private static (string Label, IReadOnlyList<TypeSyntax> Types) Signature(string label, IEnumerable<TypeSyntax> types) => (label, [.. types]);

	private static IEnumerable<TypeSyntax> ParameterTypes(BaseParameterListSyntax parameters) =>
		parameters.Parameters.Select(static parameter => parameter.Type).OfType<TypeSyntax>();

	private static IEnumerable<TypeSyntax> ConstraintTypes(SyntaxList<TypeParameterConstraintClauseSyntax> clauses) =>
		clauses.SelectMany(static clause => clause.Constraints).OfType<TypeConstraintSyntax>().Select(static constraint => constraint.Type);

	private static string TypeNameOf(SyntaxToken identifier, TypeParameterListSyntax? typeParameters) =>
		typeParameters is null ? identifier.ValueText : $"{identifier.ValueText}`{typeParameters.Parameters.Count}";

	private static bool IsTopLevel(MemberDeclarationSyntax type) => type.Parent is not BaseTypeDeclarationSyntax;

	// A type is exported when it is public, or - inside an exported type - protected in a class that can be derived from; a type of a namespace is exported by public alone.
	private static bool IsTypeExported(SyntaxTokenList modifiers, bool containerDerivable, bool isTopLevel) =>
		modifiers.Any(SyntaxKind.PublicKeyword)
		|| (!isTopLevel && containerDerivable && IsProtected(modifiers));

	// A member is exported when it is public, protected in a class that can be derived from, or - in an interface - declared without an access modifier.
	private static bool IsMemberExported(SyntaxTokenList modifiers, bool inInterface, bool derivable) =>
		modifiers.Any(SyntaxKind.PublicKeyword)
		|| (derivable && IsProtected(modifiers))
		|| (inInterface && !modifiers.Any(static modifier => modifier.Kind() is SyntaxKind.PrivateKeyword or SyntaxKind.ProtectedKeyword or SyntaxKind.InternalKeyword));

	private static bool IsProtected(SyntaxTokenList modifiers) => modifiers.Any(SyntaxKind.ProtectedKeyword) && !modifiers.Any(SyntaxKind.PrivateKeyword);

	private sealed record ExportedDeclaration(string Line, IReadOnlyList<(string Label, IReadOnlyList<TypeSyntax> Types)> Signatures);
}
