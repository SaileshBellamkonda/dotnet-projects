// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The rule that the core holds no default port of a protocol: no integer literal 22 or 23 is assigned to, returned as, defaulted to or compared with a member, local or parameter whose name ends in <c>Port</c>. A protocol
/// package carries its own default port, so the core can serve a protocol that it has never heard of.
/// </summary>
/// <remarks>
/// <para>
/// The rule reads the syntax tree, so a number in a comment or a string is never a finding. A name is a port name when its last word is <c>port</c> in any case: the words of a name are split at underscores and at changes of case, so
/// <c>port</c>, <c>PORT</c>, <c>DefaultPort</c>, <c>sshPort</c>, <c>SSHPort</c> and <c>DEFAULT_PORT</c> count, while <c>Transport</c>, <c>Report</c>, <c>Support</c>, <c>Ports</c> and <c>PortNumber</c> do not. A value is a literal when it
/// is one, possibly inside parentheses, a cast, a <c>checked</c> expression, an arm of a conditional or of a <c>switch</c> expression, or the right side of <c>??</c>; its value is compared as a number, so <c>0x16</c> and <c>2_2</c> are 22. A
/// literal in the argument of a call that is not named for a port (<c>Math.Max(22, 1)</c>) is not read. A name behind a conditional access counts as the name of the member (<c>device?.Port</c> is named <c>Port</c>).
/// </para>
/// <para>
/// The forms that are read: an assignment (also in an object initializer and in a <c>with</c> expression), the initializer of a variable, a field, a constant or a property, the default of a parameter, a named argument, the value of a
/// <c>return</c> or of an expression body in a method, local function or property named for a port, a comparison, an <c>is</c> pattern, the labels of a <c>switch</c> statement or the arms of a <c>switch</c> expression that
/// is given a port, and a property pattern that tests a member named for a port (<c>device is { Port: 22 }</c>, <c>{ Target.Port: 22 }</c>), wherever the pattern stands.
/// </para>
/// </remarks>
internal static partial class CorePortRules
{
	/// <summary>
	/// The name that findings of this rule start with.
	/// </summary>
	public const string RULE = "core-port-literal";

	/// <summary>
	/// The folder that the rule scans.
	/// </summary>
	public const string SCAN_ROOT = "src/nettiller/Core";

	private const string PORT_WORD = "port";

	private static readonly FrozenSet<long> _protocolPorts = FrozenSet.Create<long>(22, 23);

	private static readonly FrozenSet<SyntaxKind> _comparisons = FrozenSet.Create(
		SyntaxKind.EqualsExpression,
		SyntaxKind.NotEqualsExpression,
		SyntaxKind.LessThanExpression,
		SyntaxKind.LessThanOrEqualExpression,
		SyntaxKind.GreaterThanExpression,
		SyntaxKind.GreaterThanOrEqualExpression);

	/// <summary>
	/// Determines whether an identifier is named for a port.
	/// </summary>
	/// <param name="name">The identifier.</param>
	/// <returns><see langword="true"/> when the last word of the name, split at underscores and at changes of case, is <c>port</c> in any case.</returns>
	public static bool IsPortName(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		MatchCollection words = Words().Matches(name);

		return words.Count > 0 && string.Equals(words[^1].Value, PORT_WORD, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Finds the protocol default ports that a file holds.
	/// </summary>
	/// <param name="file">The parsed file.</param>
	/// <returns>One finding per literal, in source order; empty when the file holds none.</returns>
	public static IReadOnlyList<SourceViolation> Scan(CSharpSourceFile file)
	{
		ArgumentNullException.ThrowIfNull(file);

		SortedDictionary<int, SourceViolation> found = [];

		foreach (SyntaxNode node in file.Tree.GetRoot().DescendantNodes())
		{
			switch (node)
			{
				case AssignmentExpressionSyntax assignment:
					Report(file, found, NameOf(assignment.Left), assignment.Right, "is assigned");
					break;

				case VariableDeclaratorSyntax { Initializer: { } initializer } declarator:
					Report(file, found, declarator.Identifier.ValueText, initializer.Value, "is assigned");
					break;

				case PropertyDeclarationSyntax { Initializer: { } initializer } property:
					Report(file, found, property.Identifier.ValueText, initializer.Value, "is assigned");
					break;

				case ParameterSyntax { Default: { } fallback } parameter:
					Report(file, found, parameter.Identifier.ValueText, fallback.Value, "defaults to");
					break;

				case ArgumentSyntax { NameColon: { } colon } argument:
					Report(file, found, colon.Name.Identifier.ValueText, argument.Expression, "is passed");
					break;

				case ReturnStatementSyntax { Expression: { } returned }:
					Report(file, found, MemberNameOf(node), returned, "returns");
					break;

				case ArrowExpressionClauseSyntax arrow:
					Report(file, found, ArrowMemberNameOf(arrow), arrow.Expression, "returns");
					break;

				case BinaryExpressionSyntax binary when _comparisons.Contains(binary.Kind()):
					Report(file, found, NameOf(binary.Left), binary.Right, "is compared with");
					Report(file, found, NameOf(binary.Right), binary.Left, "is compared with");
					break;

				case IsPatternExpressionSyntax test:
					ReportPattern(file, found, NameOf(test.Expression), test.Pattern);
					break;

				case SubpatternSyntax subpattern:
					ReportPattern(file, found, SubpatternNameOf(subpattern), subpattern.Pattern);
					break;

				case SwitchStatementSyntax switchStatement:
					foreach (SwitchLabelSyntax label in switchStatement.Sections.SelectMany(static section => section.Labels))
					{
						switch (label)
						{
							case CaseSwitchLabelSyntax caseLabel:
								Report(file, found, NameOf(switchStatement.Expression), caseLabel.Value, "is compared with");
								break;
							case CasePatternSwitchLabelSyntax patternLabel:
								ReportPattern(file, found, NameOf(switchStatement.Expression), patternLabel.Pattern);
								break;
						}
					}

					break;

				case SwitchExpressionSyntax switchExpression:
					foreach (SwitchExpressionArmSyntax arm in switchExpression.Arms)
					{
						ReportPattern(file, found, NameOf(switchExpression.GoverningExpression), arm.Pattern);
					}

					break;
			}
		}

		return [.. found.Values];
	}

	private static void Report(CSharpSourceFile file, SortedDictionary<int, SourceViolation> found, string? name, ExpressionSyntax? value, string how)
	{
		if (name is null || !IsPortName(name))
		{
			return;
		}

		foreach (LiteralExpressionSyntax literal in LeafLiterals(value))
		{
			ReportLiteral(file, found, name, literal, how);
		}
	}

	private static void ReportPattern(CSharpSourceFile file, SortedDictionary<int, SourceViolation> found, string? name, PatternSyntax pattern)
	{
		if (name is null || !IsPortName(name))
		{
			return;
		}

		foreach (LiteralExpressionSyntax literal in pattern.DescendantNodesAndSelf().OfType<LiteralExpressionSyntax>())
		{
			ReportLiteral(file, found, name, literal, "is compared with");
		}
	}

	private static void ReportLiteral(CSharpSourceFile file, SortedDictionary<int, SourceViolation> found, string name, LiteralExpressionSyntax literal, string how)
	{
		if (ValueOf(literal) is { } value && _protocolPorts.Contains(value))
		{
			found.TryAdd(
				literal.SpanStart,
				new SourceViolation(
					file.RelativePath,
					CSharpSourceFile.LineOf(literal),
					RULE,
					$"'{name}' {how} the literal {value.ToString(CultureInfo.InvariantCulture)}, the default port of a protocol: the core keeps no default port of a protocol; the package of the protocol carries it."));
		}
	}

	private static long? ValueOf(LiteralExpressionSyntax literal) =>
		literal.IsKind(SyntaxKind.NumericLiteralExpression)
			? literal.Token.Value switch
			{
				int value => value,
				uint value => value,
				long value => value,
				ulong value when value <= long.MaxValue => (long)value,
				_ => null,
			}
			: null;

	// The literals that an expression hands on as its value: itself, or the value inside a parenthesis, a cast or a checked expression, either side of a conditional, the right side of ?? (and its left), and the arms of a switch expression.
	private static IEnumerable<LiteralExpressionSyntax> LeafLiterals(ExpressionSyntax? expression) => expression switch
	{
		LiteralExpressionSyntax literal => [literal],
		ParenthesizedExpressionSyntax parenthesized => LeafLiterals(parenthesized.Expression),
		CastExpressionSyntax cast => LeafLiterals(cast.Expression),
		CheckedExpressionSyntax checkedExpression => LeafLiterals(checkedExpression.Expression),
		PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression) => LeafLiterals(postfix.Operand),
		ConditionalExpressionSyntax conditional => [.. LeafLiterals(conditional.WhenTrue), .. LeafLiterals(conditional.WhenFalse)],
		BinaryExpressionSyntax coalesce when coalesce.IsKind(SyntaxKind.CoalesceExpression) => [.. LeafLiterals(coalesce.Left), .. LeafLiterals(coalesce.Right)],
		SwitchExpressionSyntax switchExpression => [.. switchExpression.Arms.SelectMany(static arm => LeafLiterals(arm.Expression))],
		_ => [],
	};

	// The member that a property pattern tests: the name before the colon, whether it is a plain name or an extended path (Target.Port).
	private static string? SubpatternNameOf(SubpatternSyntax subpattern) => subpattern.ExpressionColon switch
	{
		ExpressionColonSyntax colon => NameOf(colon.Expression),
		NameColonSyntax colon => colon.Name.Identifier.ValueText,
		_ => null,
	};

	// The name that an expression is known by: an identifier, the last name of a member access, the name behind a conditional access, or the name behind a parenthesis or a null-forgiving operator.
	private static string? NameOf(ExpressionSyntax? expression) => expression switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
		ConditionalAccessExpressionSyntax conditional => NameOf(conditional.WhenNotNull),
		ParenthesizedExpressionSyntax parenthesized => NameOf(parenthesized.Expression),
		PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression) => NameOf(postfix.Operand),
		_ => null,
	};

	// The name of the method, local function or property whose body holds a statement; a lambda has no name and ends the search.
	private static string? MemberNameOf(SyntaxNode node)
	{
		foreach (SyntaxNode ancestor in node.Ancestors())
		{
			switch (ancestor)
			{
				case MethodDeclarationSyntax method:
					return method.Identifier.ValueText;
				case LocalFunctionStatementSyntax local:
					return local.Identifier.ValueText;
				case AccessorDeclarationSyntax { Parent: AccessorListSyntax { Parent: PropertyDeclarationSyntax property } }:
					return property.Identifier.ValueText;
				case AnonymousFunctionExpressionSyntax or BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax:
					return null;
			}
		}

		return null;
	}

	private static string? ArrowMemberNameOf(ArrowExpressionClauseSyntax arrow) => arrow.Parent switch
	{
		MethodDeclarationSyntax method => method.Identifier.ValueText,
		LocalFunctionStatementSyntax local => local.Identifier.ValueText,
		PropertyDeclarationSyntax property => property.Identifier.ValueText,
		AccessorDeclarationSyntax { Parent: AccessorListSyntax { Parent: PropertyDeclarationSyntax property } } => property.Identifier.ValueText,
		_ => null,
	};

	/// <summary>
	/// Matches the words of an identifier: a run of capitals that is not the start of a capitalized word, a capitalized word, or a run of lower-case letters and digits; underscores match nothing and so separate words.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex("[A-Z]+(?![a-z])|[A-Z][a-z0-9]*|[a-z0-9]+", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex Words();
}
