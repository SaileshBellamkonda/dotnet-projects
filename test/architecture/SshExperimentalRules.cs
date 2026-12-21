// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The rules on the experimental marks of the <c>ssh</c> product.
/// </summary>
/// <remarks>
/// <para>
/// Each <c>ExperimentalAttribute</c>, in code or as an <c>AssemblyAttribute</c> item, has a literal id of the form
/// <c>GBSSH</c> and three digits that has a row in the registry, and a literal <c>UrlFormat</c> below the SSH part of the
/// published guide. No id has two rows. The rules do not decide which features are experimental.
/// </para>
/// </remarks>
internal static partial class SshExperimentalRules
{
	/// <summary>The registry of the ids.</summary>
	public const string REGISTRY_PATH = "docs/dev/experimental-ids.md";

	private const string RULE = "experimental";

	private const string GUIDE = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/";

	/// <summary>
	/// Reads the table of the registry whose first column is <c>Id</c>.
	/// </summary>
	/// <param name="path">The path used in findings.</param>
	/// <param name="text">The Markdown text.</param>
	/// <returns>The registered ids and the faults of the table.</returns>
	public static (ImmutableHashSet<string> Ids, IReadOnlyList<SourceViolation> Violations) ReadRegistry(string path, string text)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentNullException.ThrowIfNull(text);

		HashSet<string> ids = new(StringComparer.Ordinal);
		List<SourceViolation> violations = [];
		bool found = false;
		bool inTable = false;
		int line = 0;

		foreach (string row in text.ReplaceLineEndings("\n").Split('\n'))
		{
			line++;

			if (!row.StartsWith('|'))
			{
				inTable = false;
				continue;
			}

			string[] cells = [.. row.Trim().Trim('|').Split('|').Select(static cell => cell.Trim().Trim('`'))];

			if (cells[0] == "Id")
			{
				found = inTable = true;
			}
			else if (inTable && !row.StartsWith("|-", StringComparison.Ordinal) && !row.StartsWith("| -", StringComparison.Ordinal))
			{
				if (!IdPattern().IsMatch(cells[0]))
				{
					violations.Add(new SourceViolation(path, line, RULE, $"'{cells[0]}' is not an id of the form GBSSH and three digits"));
				}
				else if (!ids.Add(cells[0]))
				{
					violations.Add(new SourceViolation(path, line, RULE, $"{cells[0]} has two rows"));
				}
				else if (cells.Length < 2 || cells[1].Length == 0)
				{
					violations.Add(new SourceViolation(path, line, RULE, $"{cells[0]} names no feature"));
				}
			}
		}

		if (!found)
		{
			violations.Add(new SourceViolation(path, 0, RULE, "the registry has no table whose first column is Id"));
		}

		return ([.. ids], violations);
	}

	/// <summary>
	/// Finds the wrong marks of a C# file.
	/// </summary>
	/// <param name="file">The parsed file.</param>
	/// <param name="ids">The registered ids.</param>
	/// <returns>One finding per wrong mark.</returns>
	public static IReadOnlyList<SourceViolation> Find(CSharpSourceFile file, ImmutableHashSet<string> ids)
	{
		ArgumentNullException.ThrowIfNull(file);
		ArgumentNullException.ThrowIfNull(ids);

		List<SourceViolation> violations = [];

		foreach (AttributeSyntax attribute in file.Tree.GetRoot().DescendantNodes().OfType<AttributeSyntax>())
		{
			string name = attribute.Name.ToString().Split('.', ':')[^1];

			if (name is not ("Experimental" or "ExperimentalAttribute"))
			{
				continue;
			}

			SeparatedSyntaxList<AttributeArgumentSyntax> arguments = attribute.ArgumentList?.Arguments ?? default;
			string? id = Literal(arguments.FirstOrDefault(static argument => argument.NameEquals is null));
			string? url = Literal(arguments.FirstOrDefault(static argument => argument.NameEquals?.Name.Identifier.Text == "UrlFormat"));

			if (Fault(id, url, ids) is { } fault)
			{
				violations.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(attribute), RULE, fault));
			}
		}

		return violations;
	}

	/// <summary>
	/// Finds the wrong marks that a project, props or targets file gives to a whole assembly.
	/// </summary>
	/// <param name="path">The path used in findings.</param>
	/// <param name="text">The XML text.</param>
	/// <param name="ids">The registered ids.</param>
	/// <returns>One finding per wrong mark.</returns>
	public static IReadOnlyList<SourceViolation> FindInBuildFile(string path, string text, ImmutableHashSet<string> ids)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(ids);

		return
		[
			.. XDocument.Parse(text)
				.Descendants("AssemblyAttribute")
				.Where(static item => item.Attribute("Include")?.Value.EndsWith("ExperimentalAttribute", StringComparison.Ordinal) == true)
				.Select(item => Fault(Metadata(item, "_Parameter1"), Metadata(item, "UrlFormat"), ids))
				.OfType<string>()
				.Select(fault => new SourceViolation(path, 0, RULE, fault)),
		];
	}

	private static string? Metadata(XElement item, string name) => item.Attribute(name)?.Value ?? item.Element(name)?.Value;

	private static string? Literal(AttributeArgumentSyntax? argument) =>
		argument?.Expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)
			? literal.Token.ValueText
			: null;

	private static string? Fault(string? id, string? url, ImmutableHashSet<string> ids) =>
		id is null || !IdPattern().IsMatch(id) ? $"the id must be a literal GBSSH and three digits, not '{id}'"
		: !ids.Contains(id) ? $"{id} has no row in {REGISTRY_PATH}"
		: url?.StartsWith(GUIDE, StringComparison.Ordinal) != true ? $"{id} needs a literal UrlFormat below {GUIDE}"
		: null;

	[GeneratedRegex(@"^GBSSH\d{3}$", RegexOptions.CultureInvariant)]
	private static partial Regex IdPattern();
}
