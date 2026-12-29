// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// Reads the metric tag keys of source files and judges them against the keys whose values are bounded.
/// </summary>
/// <remarks>
/// <para>
/// A file that records metrics is one that names the metrics namespace, a <c>TagList</c> or a tag pair. In such a file a
/// tag is read from a tag pair, however it is made, from a pair of an initializer, and from a two-argument <c>Add</c>
/// that is not one of a counter. A key is read from a literal or a constant of the same file; anything else is reported,
/// so that no key is out of sight.
/// </para>
/// <para>
/// The keys are judged, not the values: a value a peer chose has to be mapped to a known one before it is recorded.
/// Span attributes are not metric tags and are not read.
/// </para>
/// </remarks>
internal static class TelemetryCardinalityRules
{
	private const string RULE = "metric cardinality";

	/// <summary>The tag keys of the <c>ssh</c> product.</summary>
	public static readonly ImmutableArray<string> BoundedSshKeys =
	[
		"error.type", // The type of an exception, or a fixed word.
		"http.response.status_code", // The status this side answers with.
		"ssh.auth.method", // A method the client has or the server knows, else other.
		"ssh.auth.result",
		"ssh.channel.failure_reason",
		"ssh.channel.type",
		"ssh.disconnect.reason",
		"ssh.forwarding.side",
		"ssh.kex.algorithm", // One this side registered.
		"ssh.reported", // Only true.
		"ssh.role",
		"ssh.session.request",
		"ssh.sftp.request",
		"ssh.sftp.status",
		"ssh.sftp.transfer.direction",
		"ssh.socks.reply", // The reply this side sends.
	];

	/// <summary>Finds the tag keys of files that record metrics.</summary>
	/// <param name="files">The source files.</param>
	/// <returns>Each key with its file and line; the key is <see langword="null"/> where the text does not say it.</returns>
	public static IEnumerable<(CSharpSourceFile File, int Line, string? Key)> Keys(IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		foreach (CSharpSourceFile file in files)
		{
			List<SyntaxNode> nodes = [.. file.Tree.GetRoot().DescendantNodes()];

			if (!RecordsMetrics(nodes))
			{
				continue;
			}

			ILookup<string, string> constants = Constants(nodes);
			HashSet<string> counters = Counters(nodes);

			foreach (SyntaxNode node in nodes)
			{
				if (KeyOf(node, counters) is ExpressionSyntax key)
				{
					yield return (file, CSharpSourceFile.LineOf(node), TextOf(key, constants));
				}
			}
		}
	}

	/// <summary>Finds the tags whose key is not known to have bounded values.</summary>
	/// <param name="files">The source files.</param>
	/// <returns>The findings.</returns>
	public static IEnumerable<SourceViolation> Find(IEnumerable<CSharpSourceFile> files)
	{
		foreach ((CSharpSourceFile file, int line, string? key) in Keys(files))
		{
			if (key is null)
			{
				yield return new SourceViolation(file.RelativePath, line, RULE, "the tag key cannot be read; write it as a literal or a constant of the file");
			}
			else if (!BoundedSshKeys.Contains(key, StringComparer.Ordinal))
			{
				yield return new SourceViolation(file.RelativePath, line, RULE, $"the tag '{key}' is not one whose values are known to be bounded");
			}
		}
	}

	private static bool RecordsMetrics(List<SyntaxNode> nodes) => nodes.Any(static node => node switch
	{
		IdentifierNameSyntax name => name.Identifier.ValueText is "TagList" or "Metrics",
		GenericNameSyntax generic => generic.Identifier.ValueText == "KeyValuePair"
			&& generic.TypeArgumentList.Arguments is [_, var value]
			&& value.ToString().StartsWith("object", StringComparison.Ordinal),
		_ => false,
	});

	private static ILookup<string, string> Constants(List<SyntaxNode> nodes) => nodes
		.OfType<VariableDeclaratorSyntax>()
		.Where(static variable => variable.Parent?.Parent is FieldDeclarationSyntax { Modifiers: var field } && field.Any(SyntaxKind.ConstKeyword)
			|| variable.Parent?.Parent is LocalDeclarationStatementSyntax { IsConst: true })
		.Where(static variable => variable.Initializer?.Value.IsKind(SyntaxKind.StringLiteralExpression) == true)
		.ToLookup(
			static variable => variable.Identifier.ValueText,
			static variable => ((LiteralExpressionSyntax)variable.Initializer!.Value).Token.ValueText,
			StringComparer.Ordinal);

	// The names that hold a counter, whose Add takes a measurement and not a tag.
	private static HashSet<string> Counters(List<SyntaxNode> nodes) => new(
		nodes.SelectMany(static node => node switch
		{
			VariableDeclarationSyntax declaration when IsCounter(declaration.Type) => declaration.Variables.Select(static variable => variable.Identifier.ValueText),
			ParameterSyntax { Type: TypeSyntax type } parameter when IsCounter(type) => [parameter.Identifier.ValueText],
			PropertyDeclarationSyntax property when IsCounter(property.Type) => [property.Identifier.ValueText],
			_ => [],
		}),
		StringComparer.Ordinal);

	private static bool IsCounter(TypeSyntax type) => SimpleName(type) is "Counter" or "UpDownCounter";

	private static string? SimpleName(SyntaxNode? node) => node switch
	{
		SimpleNameSyntax name => name.Identifier.ValueText,
		QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		NullableTypeSyntax nullable => SimpleName(nullable.ElementType),
		_ => null,
	};

	// The expression that names a tag at this node, or null when the node makes no tag.
	private static ExpressionSyntax? KeyOf(SyntaxNode node, HashSet<string> counters) => node switch
	{
		InitializerExpressionSyntax { Expressions: [var key, _] } pair when pair.IsKind(SyntaxKind.ComplexElementInitializerExpression) => key,
		ObjectCreationExpressionSyntax { ArgumentList.Arguments: [var key, _] } creation when SimpleName(creation.Type) == "KeyValuePair" => key.Expression,
		ImplicitObjectCreationExpressionSyntax { ArgumentList.Arguments: [var key, _] } => key.Expression,
		InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access, ArgumentList.Arguments: [var key, _] }
			when IsTagCall(access, counters) => key.Expression,
		_ => null,
	};

	private static bool IsTagCall(MemberAccessExpressionSyntax access, HashSet<string> counters) => access.Name.Identifier.ValueText switch
	{
		"Add" => !(SimpleName(access.Expression) is string receiver && counters.Contains(receiver)),
		"Create" => SimpleName(access.Expression) == "KeyValuePair",
		_ => false,
	};

	private static string? TextOf(ExpressionSyntax key, ILookup<string, string> constants) => key switch
	{
		LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) => literal.Token.ValueText,

		// Two constants of one name in a file must agree for the name to say what the key is.
		IdentifierNameSyntax name => constants[name.Identifier.ValueText].Distinct(StringComparer.Ordinal).ToList() is [var value] ? value : null,
		_ => null,
	};
}
