// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// Tests of the rule that each endpoint protocol package keeps its log event ids in a block of its own inside the ids 7000 to 7399, and that no two blocks share an id, so two protocols of one host never write the same event id.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Blocks"/> is the allotment: a new protocol package adds its row there. The ids read are the event ids of <c>[LoggerMessage]</c> and <c>[LocalizedLoggerMessage]</c> methods and the bounds of every
/// <c>LogEventRange</c> the package declares. An id is a literal or a constant of the package; one that is missing or cannot be read is reported, not skipped.
/// </para>
/// <para>
/// The session transports are not judged: their blocks are in the connection thousand (see <see cref="EndpointRegistrationRuleTests.SessionTransports"/>).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class ProtocolLogRangeRuleTests
{
	private const int FIRST_PROTOCOL_ID = 7000;

	private const int LAST_PROTOCOL_ID = 7399;

	private const string PROBE = "NetTiller.Protocol.Acme";

	private static readonly ImmutableArray<ProtocolBlock> Blocks = [new("NetTiller.Protocol.NetConf", 7100, 7199), new("NetTiller.Protocol.RestConf", 7200, 7299)];

	private static readonly ImmutableArray<ProtocolBlock> ProbeBlocks = [new(PROBE, 7100, 7199)];

	/// <summary>
	/// Verifies that blocks that lie inside the protocol ids and do not touch are accepted, the first and the last id included.
	/// </summary>
	[Fact]
	public void TableRule_AcceptsSeparateBlocksInsideTheProtocolIds()
	{
		// Arrange
		ProtocolBlock[] blocks = [new("A", 7000, 7099), new("B", 7100, 7199), new("C", 7300, 7399)];

		// Act
		List<string> violations = FindTableViolations(blocks);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a block that shares an id with another, leaves the protocol ids, ends before it starts, or is the second of its package is reported.
	/// </summary>
	/// <param name="first">The first id of the block added to a table that holds 7200 to 7299 for package A.</param>
	/// <param name="last">The last id of that block.</param>
	/// <param name="package">The package of that block.</param>
	/// <param name="expected">A part of the finding.</param>
	[Theory]
	[InlineData(7299, 7350, "B", "share ids")]
	[InlineData(7150, 7200, "B", "share ids")]
	[InlineData(7210, 7220, "B", "share ids")]
	[InlineData(6900, 6999, "B", "outside 7000 to 7399")]
	[InlineData(7300, 7400, "B", "outside 7000 to 7399")]
	[InlineData(7350, 7300, "B", "ends before it starts")]
	[InlineData(7300, 7399, "A", "has two blocks")]
	public void TableRule_ReportsABlockThatBreaksTheAllotment(int first, int last, string package, string expected)
	{
		// Arrange
		ProtocolBlock[] blocks = [new("A", 7200, 7299), new(package, first, last)];

		// Act
		List<string> violations = FindTableViolations(blocks);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains(expected, violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that ids inside the block pass in every form the package can write them, and that a package without a log event needs nothing.
	/// </summary>
	/// <param name="source">The only source of the probe package.</param>
	[Theory]
	[InlineData("internal static class L { [LoggerMessage(EventId = 7100, Level = LogLevel.Debug, Message = \"m\")] static partial void A(); }")]
	[InlineData("internal static class L { const int FIRST = 7100; const int USED = FIRST; [LoggerMessage(EventId = USED, Message = \"m\")] static partial void A(); }")]
	[InlineData("internal static class Ids { internal const int USED = 7199; } internal static class L { [LocalizedLoggerMessage(Ids.USED, LogLevel.Debug, \"m\")] static partial void A(); }")]
	[InlineData("internal static class L { const int FIRST = 7100; const int LAST = 7199; static LogEventRange Block { get; } = new(\"Acme\", FIRST, LAST); }")]
	[InlineData("public sealed class Plain { const int TIMEOUT = 30; }")]
	public void PackageRule_AcceptsIdsInsideTheBlockOfThePackage(string source)
	{
		// Arrange
		CSharpSourceFile file = Source(source);

		// Act
		List<string> violations = FindPackageViolations(PROBE, [file], ProbeBlocks);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that an id or a range bound outside the block, an id that cannot be read and a message without an id are reported.
	/// </summary>
	/// <param name="source">The only source of the probe package.</param>
	/// <param name="expected">A part of the finding.</param>
	[Theory]
	[InlineData("internal static class L { [LoggerMessage(EventId = 7200, Message = \"m\")] static partial void A(); }", "7200 is outside the block 7100 to 7199")]
	[InlineData("internal static class L { [LocalizedLoggerMessage(7099, LogLevel.Debug, \"m\")] static partial void A(); }", "7099 is outside the block 7100 to 7199")]
	[InlineData("internal static class L { static LogEventRange Block { get; } = new(\"Acme\", 7100, 7299); }", "7299 is outside the block 7100 to 7199")]
	[InlineData("internal static class L { static readonly object Block = new LogEventRange(\"Acme\", 7000, 7199); }", "7000 is outside the block 7100 to 7199")]
	[InlineData("internal static class L { [LoggerMessage(EventId = Other.ID, Message = \"m\")] static partial void A(); }", "cannot be read")]
	[InlineData("internal static class L { [LoggerMessage(LogLevel.Debug, \"m\")] static partial void A(); }", "cannot be read")]
	public void PackageRule_ReportsAnIdOutsideTheBlockOfThePackage(string source, string expected)
	{
		// Arrange
		CSharpSourceFile file = Source(source);

		// Act
		List<string> violations = FindPackageViolations(PROBE, [file], ProbeBlocks);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains(expected, violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a package that writes a log event and has no block of its own is reported.
	/// </summary>
	[Fact]
	public void PackageRule_ReportsAPackageWithoutABlock()
	{
		// Arrange
		CSharpSourceFile file = Source("internal static class L { [LoggerMessage(EventId = 7100, Message = \"m\")] static partial void A(); }");

		// Act
		List<string> violations = FindPackageViolations("NetTiller.Protocol.Other", [file], ProbeBlocks);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal("NetTiller.Protocol.Other writes log events but no block of ids is allotted to it", violation);
	}

	/// <summary>
	/// Verifies, on the tree, that the allotted blocks are sound and that every endpoint protocol package keeps its ids in its own block. RESTCONF must be among the packages judged, so the rule cannot pass because it found none.
	/// </summary>
	[Fact]
	public void EndpointProtocolPackages_OnTheTree_ShouldKeepTheirLogEventIdsInTheirBlock()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		ImmutableArray<ProjectNode> packages = EndpointRegistrationRuleTests.EndpointProtocolPackages(graph);
		List<string> violations =
		[
			.. FindTableViolations(Blocks),
			.. packages.SelectMany(package => FindPackageViolations(package.Name, EndpointRegistrationRuleTests.ReadSources(graph.RepositoryRoot, package.RelativePath), Blocks)),
		];

		// Assert
		Assert.Contains("NetTiller.Protocol.RestConf", packages.Select(static package => package.Name));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Log event ids of protocol packages outside their own block", violations));
	}

	private static List<string> FindTableViolations(IReadOnlyList<ProtocolBlock> blocks)
	{
		List<string> violations = [];

		for (int index = 0; index < blocks.Count; index++)
		{
			ProtocolBlock block = blocks[index];
			if (block.First > block.Last)
			{
				violations.Add($"{block.Package}: the block {block.First} to {block.Last} ends before it starts");
				continue;
			}

			if (block.First < FIRST_PROTOCOL_ID || block.Last > LAST_PROTOCOL_ID)
			{
				violations.Add($"{block.Package}: the block {block.First} to {block.Last} lies outside {FIRST_PROTOCOL_ID} to {LAST_PROTOCOL_ID}");
			}

			foreach (ProtocolBlock earlier in blocks.Take(index))
			{
				if (string.Equals(earlier.Package, block.Package, StringComparison.Ordinal))
				{
					violations.Add($"{block.Package} has two blocks");
				}
				else if (block.First <= earlier.Last && earlier.First <= block.Last)
				{
					violations.Add($"{earlier.Package} and {block.Package} share ids");
				}
			}
		}

		return violations;
	}

	private static List<string> FindPackageViolations(string package, IReadOnlyList<CSharpSourceFile> files, IReadOnlyList<ProtocolBlock> blocks)
	{
		Dictionary<(string Type, string Name), ExpressionSyntax> constants = [];

		foreach (FieldDeclarationSyntax field in files.SelectMany(static file => file.Tree.GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>()).Where(static field => field.Modifiers.Any(SyntaxKind.ConstKeyword)))
		{
			foreach (VariableDeclaratorSyntax variable in field.Declaration.Variables.Where(static variable => variable.Initializer is not null))
			{
				constants.TryAdd((TypeNameOf(field), variable.Identifier.ValueText), variable.Initializer!.Value);
			}
		}

		(string Where, ExpressionSyntax? Id, SyntaxNode Node)[] ids =
		[
			.. files.SelectMany(static file => EventIds(file.Tree.GetRoot()).Select(found => ($"{file.RelativePath}({CSharpSourceFile.LineOf(found.Node)})", found.Id, found.Node))),
		];

		if (ids.Length == 0)
		{
			return [];
		}

		if (blocks.FirstOrDefault(block => string.Equals(block.Package, package, StringComparison.Ordinal)) is not { } own)
		{
			return [$"{package} writes log events but no block of ids is allotted to it"];
		}

		List<string> violations = [];

		foreach ((string where, ExpressionSyntax? id, SyntaxNode node) in ids)
		{
			int? value = id is null ? null : Resolve(id, TypeNameOf(node), constants, []);
			if (value is null)
			{
				violations.Add($"{package}: the event id at {where} cannot be read: set it to a number or to a constant of the package");
			}
			else if (value < own.First || value > own.Last)
			{
				violations.Add($"{package}: the event id at {where} {value} is outside the block {own.First} to {own.Last}");
			}
		}

		return violations;
	}

	// The event ids of the logger attributes, then the two bounds of every LogEventRange the source creates.
	private static IEnumerable<(ExpressionSyntax? Id, SyntaxNode Node)> EventIds(SyntaxNode root)
	{
		foreach (AttributeSyntax attribute in root.DescendantNodes().OfType<AttributeSyntax>().Where(static attribute => LastNameOf(attribute.Name) is "LoggerMessage" or "LoggerMessageAttribute" or "LocalizedLoggerMessage" or "LocalizedLoggerMessageAttribute"))
		{
			AttributeArgumentSyntax[] arguments = [.. attribute.ArgumentList?.Arguments ?? default];
			AttributeArgumentSyntax[] positional = [.. arguments.Where(static argument => argument.NameEquals is null)];
			AttributeArgumentSyntax? id = arguments.FirstOrDefault(static argument => argument.NameEquals?.Name.Identifier.ValueText == "EventId" || argument.NameColon?.Name.Identifier.ValueText == "eventId")
				?? (positional.Length == 3 ? positional[0] : null);

			yield return (id?.Expression, attribute);
		}

		foreach (BaseObjectCreationExpressionSyntax creation in root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>().Where(static creation => CreatesARange(creation)))
		{
			SeparatedSyntaxList<ArgumentSyntax> arguments = creation.ArgumentList?.Arguments ?? default;
			foreach (ArgumentSyntax bound in arguments.Skip(1).Take(2))
			{
				yield return (bound.Expression, creation);
			}
		}
	}

	private static bool CreatesARange(BaseObjectCreationExpressionSyntax creation)
	{
		TypeSyntax? type = creation is ObjectCreationExpressionSyntax written
			? written.Type
			: creation.Ancestors().Select(static node => node switch
			{
				PropertyDeclarationSyntax property => property.Type,
				VariableDeclarationSyntax variable => variable.Type,
				_ => null,
			}).FirstOrDefault(static declared => declared is not null);

		return type is not null && LastNameOf(type) == "LogEventRange";
	}

	private static int? Resolve(ExpressionSyntax expression, string type, Dictionary<(string Type, string Name), ExpressionSyntax> constants, HashSet<ExpressionSyntax> visited)
	{
		if (!visited.Add(expression))
		{
			return null;
		}

		if (expression is LiteralExpressionSyntax { Token.Value: int number })
		{
			return number;
		}

		(string Type, string Name)? key = expression switch
		{
			IdentifierNameSyntax identifier => (type, identifier.Identifier.ValueText),
			MemberAccessExpressionSyntax { Expression: ExpressionSyntax holder } access => (LastNameOf(holder), access.Name.Identifier.ValueText),
			_ => null,
		};

		return key is { } found && constants.TryGetValue(found, out ExpressionSyntax? value) ? Resolve(value, found.Type, constants, visited) : null;
	}

	private static string LastNameOf(SyntaxNode node) => node switch
	{
		SimpleNameSyntax name => name.Identifier.ValueText,
		QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		_ => string.Empty,
	};

	private static string TypeNameOf(SyntaxNode node) => node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText ?? string.Empty;

	private static CSharpSourceFile Source(string text) => CSharpSourceFile.Parse("src/nettiller/Protocol/Acme/First.cs", text);

	private sealed record ProtocolBlock(string Package, int First, int Last);
}
