// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// One owner constant of a project: the string that a verb passes to the feature log as the package that records it.
/// </summary>
/// <param name="Type">The simple name of the type that declares the constant.</param>
/// <param name="Name">The name of the constant.</param>
/// <param name="Value">The string that the constant holds, with an alias of another owner constant resolved; <see langword="null"/> when the sources do not say (a computed value, a name that no source declares, a cycle).</param>
/// <param name="File">The repository-relative path of the file that declares the constant.</param>
/// <param name="Line">The line of the declaration.</param>
internal sealed record OwnerConstant(string Type, string Name, string? Value, string File, int Line);

/// <summary>
/// The rule that every owner that a verb records equals the name of the assembly that defines the verb: the owner constants of a project are compared with the assembly name that the build gives the project.
/// </summary>
/// <remarks>
/// <para>
/// An owner is a constant and is never read from the assembly at run time, so that the package stays trimmable and native-AOT compatible; this rule is the cross-package check that the constants say what the build calls the assemblies.
/// The assembly name of a project is the prefix of the product followed by the project name, which is how the shared build files compose it (no project of the product overrides it). The step layer and the activity layer of a pack are the exception: the feature they register is the pack's, so their owner is the assembly of the pack core. The owner constants are the constants named
/// <c>OWNER</c> and every constant of a type named <c>FeatureOwners</c>; a constant may name another owner constant (<c>Type.OWNER</c>), which is resolved by type and name within the project. A field named <c>OWNER</c> that is not a
/// constant is a finding, and so is a constant that the sources do not resolve to a string.
/// </para>
/// <para>
/// The rule reads declarations with the syntax parser, so an owner named in a comment or a string is never read. What it does not read is an owner passed as a literal at a call site, or one that a host supplies through a parameter:
/// the first is a convention of the verbs that the other rules and the reviews keep, the second is not the package's to name.
/// </para>
/// </remarks>
internal static class FeatureOwnerRules
{
	/// <summary>
	/// The name that findings of this rule start with.
	/// </summary>
	public const string RULE = "feature-owner";

	private const string ASSEMBLY_PREFIX = "GoldBull.";

	private const string OWNER_FIELD = "OWNER";

	private const string OWNERS_TYPE = "FeatureOwners";

	/// <summary>
	/// Gets the owner that a project of the product records its features under: its own assembly name, and for the step layer and the activity layer of a pack the assembly name of the core of the pack.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns>The prefix of the product followed by the project name, or by the name of the pack core when the project is a layer of a pack (<see cref="EngineSeamRules.IsSatelliteLayer"/>).</returns>
	public static string ExpectedOwner(string projectName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectName);

		return ASSEMBLY_PREFIX + (EngineSeamRules.IsSatelliteLayer(projectName) ? EngineSeamRules.AllowedReferencesOf(projectName)[0] : projectName);
	}

	/// <summary>
	/// Reads the owner constants of the sources.
	/// </summary>
	/// <param name="files">The parsed sources of one project, or of several.</param>
	/// <returns>The constants in file and source order, each with its value resolved when the sources allow it.</returns>
	public static IReadOnlyList<OwnerConstant> ReadOwnerConstants(IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		List<(string Type, string Name, ExpressionSyntax Value, string File, int Line)> declared = [];

		foreach (CSharpSourceFile file in files)
		{
			foreach (FieldDeclarationSyntax field in file.Tree.GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>().Where(static field => IsString(field) && field.Modifiers.Any(SyntaxKind.ConstKeyword)))
			{
				string type = TypeNameOf(field);

				foreach (VariableDeclaratorSyntax variable in field.Declaration.Variables.Where(variable => variable.Initializer is not null && IsOwnerName(type, variable.Identifier.ValueText)))
				{
					declared.Add((type, variable.Identifier.ValueText, variable.Initializer!.Value, file.RelativePath, CSharpSourceFile.LineOf(variable)));
				}
			}
		}

		Dictionary<(string Type, string Name), ExpressionSyntax> byKey = [];

		foreach ((string type, string name, ExpressionSyntax value, _, _) in declared)
		{
			byKey.TryAdd((type, name), value);
		}

		return [.. declared.Select(constant => new OwnerConstant(constant.Type, constant.Name, Resolve((constant.Type, constant.Name), byKey, []), constant.File, constant.Line))];
	}

	/// <summary>
	/// Checks the owner constants of one project.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <param name="files">The parsed sources of the project.</param>
	/// <returns>One finding per constant that does not equal <see cref="ExpectedOwner"/> or cannot be read, and one per field named <c>OWNER</c> that is not a constant.</returns>
	public static IReadOnlyList<SourceViolation> Check(string projectName, IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		string expected = ExpectedOwner(projectName);
		CSharpSourceFile[] sources = [.. files];
		List<SourceViolation> violations = [];

		foreach (OwnerConstant constant in ReadOwnerConstants(sources))
		{
			if (constant.Value is null)
			{
				violations.Add(new SourceViolation(constant.File, constant.Line, RULE, $"{constant.Type}.{constant.Name} cannot be read: write the owner as a string literal, or as another owner constant, so that it can be compared with the assembly name \"{expected}\"."));
			}
			else if (!string.Equals(constant.Value, expected, StringComparison.Ordinal))
			{
				violations.Add(new SourceViolation(constant.File, constant.Line, RULE, $"{constant.Type}.{constant.Name} is \"{constant.Value}\" but the owner of this project is \"{expected}\": the owner of a verb is the name of the assembly that defines it, and for the layer of a pack the name of the pack core."));
			}
		}

		foreach (CSharpSourceFile file in sources)
		{
			foreach (FieldDeclarationSyntax field in file.Tree.GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>().Where(static field => IsString(field) && !field.Modifiers.Any(SyntaxKind.ConstKeyword)))
			{
				foreach (VariableDeclaratorSyntax variable in field.Declaration.Variables.Where(static variable => variable.Identifier.ValueText == OWNER_FIELD))
				{
					violations.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(variable), RULE, $"{TypeNameOf(field)}.{OWNER_FIELD} must be a constant: an owner that is read at run time costs the package its trimming and native-AOT compatibility; write the assembly name \"{expected}\" as a const."));
				}
			}
		}

		return violations;
	}

	private static string? Resolve((string Type, string Name) key, Dictionary<(string Type, string Name), ExpressionSyntax> byKey, HashSet<(string Type, string Name)> visited)
	{
		if (!byKey.TryGetValue(key, out ExpressionSyntax? value) || !visited.Add(key))
		{
			return null;
		}

		return value switch
		{
			LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) => literal.Token.ValueText,
			IdentifierNameSyntax identifier => Resolve((key.Type, identifier.Identifier.ValueText), byKey, visited),
			MemberAccessExpressionSyntax { Expression: var holder } access when LastNameOf(holder) is { } type => Resolve((type, access.Name.Identifier.ValueText), byKey, visited),
			_ => null,
		};
	}

	private static string? LastNameOf(ExpressionSyntax expression) => expression switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		_ => null,
	};

	private static bool IsOwnerName(string type, string name) =>
		string.Equals(name, OWNER_FIELD, StringComparison.Ordinal) || string.Equals(type, OWNERS_TYPE, StringComparison.Ordinal);

	private static bool IsString(FieldDeclarationSyntax field) => field.Declaration.Type switch
	{
		PredefinedTypeSyntax predefined => predefined.Keyword.IsKind(SyntaxKind.StringKeyword),
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText == "String",
		_ => false,
	};

	private static string TypeNameOf(SyntaxNode node) => node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText ?? string.Empty;
}
