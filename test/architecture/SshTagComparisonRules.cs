// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The rule that every MAC of the <c>ssh</c> product compares tags in constant time.
/// </summary>
/// <remarks>
/// <para>
/// A unit test cannot measure the time of a comparison, so the source is read. A class or struct that names
/// <c>ISshMac</c> among its base types must declare <c>Verify</c>, and that method must call
/// <c>CryptographicOperations.FixedTimeEquals</c> itself and no <c>SequenceEqual</c>.
/// </para>
/// </remarks>
internal static class SshTagComparisonRules
{
	private const string RULE = "tag comparison";

	private const string CONTRACT = "ISshMac";

	/// <summary>Finds the types of some files that are MACs.</summary>
	/// <param name="files">The files.</param>
	/// <returns>Each type with its file.</returns>
	public static IEnumerable<(CSharpSourceFile File, TypeDeclarationSyntax Type)> Macs(IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		return files.SelectMany(static file => file.Tree.GetRoot()
			.DescendantNodes()
			.OfType<TypeDeclarationSyntax>()
			.Where(static type => type is not InterfaceDeclarationSyntax && type.BaseList?.Types.Any(static item => SimpleName(item.Type) == CONTRACT) == true)
			.Select(type => (file, type)));
	}

	/// <summary>Finds the MACs whose tag comparison can depend on where the tags differ.</summary>
	/// <param name="files">The files.</param>
	/// <returns>One finding for each problem.</returns>
	public static IEnumerable<SourceViolation> Find(IEnumerable<CSharpSourceFile> files)
	{
		foreach ((CSharpSourceFile file, TypeDeclarationSyntax type) in Macs(files))
		{
			MethodDeclarationSyntax? verify = type.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(static method => method.Identifier.ValueText == "Verify");

			if (verify is null)
			{
				yield return new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(type), RULE, $"'{type.Identifier.ValueText}' declares no Verify to judge");
				continue;
			}

			List<InvocationExpressionSyntax> calls = [.. verify.DescendantNodes().OfType<InvocationExpressionSyntax>()];

			if (!calls.Exists(static call => Member(call) is ("CryptographicOperations", "FixedTimeEquals")))
			{
				yield return new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(verify), RULE, "Verify does not call CryptographicOperations.FixedTimeEquals");
			}

			if (calls.Exists(static call => Member(call).Name == "SequenceEqual"))
			{
				yield return new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(verify), RULE, "Verify calls SequenceEqual, which stops at the first difference");
			}
		}
	}

	private static string? SimpleName(TypeSyntax type) => type switch
	{
		QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
		AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
		SimpleNameSyntax simple => simple.Identifier.ValueText,
		_ => null,
	};

	private static (string? Type, string? Name) Member(InvocationExpressionSyntax call) =>
		call.Expression is MemberAccessExpressionSyntax access
			? ((access.Expression as TypeSyntax is { } type ? SimpleName(type) : (access.Expression as MemberAccessExpressionSyntax)?.Name.Identifier.ValueText), access.Name.Identifier.ValueText)
			: (null, null);
}
