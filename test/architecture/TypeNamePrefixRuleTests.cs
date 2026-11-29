// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Tests of the rule that a public type of the nettiller product carries no product prefix in its name: the names that do are grandfathered, so the list can only shrink, and a new one fails. The probes prove that the rule
/// fails on a new prefixed name of every kind of type and stays quiet on the names and the types that are not covered.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class TypeNamePrefixRuleTests
{
	/// <summary>
	/// Verifies that a public type whose name starts with the name of the product or of the company is found, whatever kind of type it is: a class, a record, a record struct, a struct, an enumeration, a delegate, a nested type of a
	/// public type, a generic type, a partial type that is declared twice, and an interface whose name carries the prefix behind the letter I.
	/// </summary>
	[Fact]
	public void FindPrefixedTypes_OnPublicTypesOfEveryKind_ListsTheNamesOnce()
	{
		// Arrange
		CSharpSourceFile first = Source(
			"src/nettiller/Acme/First.cs",
			"namespace Probe; public class NetTillerClassy { } public sealed record GoldBullRecordy(int A); public record struct NetTillerPoint(int X); public readonly struct GoldBullId { } public enum NetTillerKind { A } "
			+ "public delegate void NetTillerCallback(); public interface INetTillerThing { } public interface IGoldBullThing { } public class NetTillerBox<T> { } public static partial class NetTillerParts { } "
			+ "public class Outer { public class NetTillerInner { public enum GoldBullDeep { A } } }");
		CSharpSourceFile second = Source("src/nettiller/Acme/Second.cs", "namespace Probe; public static partial class NetTillerParts { }");

		// Act
		IReadOnlyList<string> names = TypeNamePrefixRules.FindPrefixedTypes([first, second]);

		// Assert
		Assert.Equal(
			["GoldBullDeep", "GoldBullId", "GoldBullRecordy", "IGoldBullThing", "INetTillerThing", "NetTillerBox", "NetTillerCallback", "NetTillerClassy", "NetTillerInner", "NetTillerKind", "NetTillerParts", "NetTillerPoint"],
			names);
	}

	/// <summary>
	/// Verifies the types and names that are not covered: a type that is not public (also a public type nested in one), a name that carries the word elsewhere or in another case, a class that merely starts with the letter I, and a
	/// name without the prefix.
	/// </summary>
	/// <param name="source">The source of the probe.</param>
	[Theory]
	[InlineData("namespace Probe; internal class NetTillerHidden { } internal interface INetTillerHidden { } file class GoldBullFile { }")]
	[InlineData("namespace Probe; public class Outer { internal class NetTillerNope { } private class GoldBullNope { } protected class NetTillerProtected { } }")]
	[InlineData("namespace Probe; internal class Outer { public class NetTillerNested { } }")]
	[InlineData("namespace Probe; public class Nettiller { } public class ANetTiller { } public class DeviceNetTiller { } public class Thing { } public class Pilot { } public class netTillerLower { }")]
	[InlineData("namespace Probe; public class INetTillerClass { } public class IGoldBullClass { } public interface INet { } public interface Inettiller { }")]
	[InlineData("namespace Probe; public interface IWidget { } public interface Interface { } public enum Kind { NetTillerMember } public class Holder { public int NetTillerField; public void GoldBullMethod() { } }")]
	[InlineData("namespace Probe; /// <summary>The public class NetTillerCommented is not here.</summary>\npublic class Plain { private const string TEXT = \"public class NetTillerText { }\"; }")]
	public void FindPrefixedTypes_OnTypesThatAreNotCovered_ListsNothing(string source)
	{
		// Arrange
		CSharpSourceFile file = Source("src/nettiller/Acme/First.cs", source);

		// Act
		IReadOnlyList<string> names = TypeNamePrefixRules.FindPrefixedTypes([file]);

		// Assert
		Assert.Empty(names);
	}

	/// <summary>
	/// Verifies that a new public type with a prefix is reported with the file and the line of its first declaration, once, and that the rule keeps the names that are grandfathered quiet.
	/// </summary>
	[Fact]
	public void Check_OnANewPrefixedType_ReportsItAndKeepsTheGrandfatheredOnesQuiet()
	{
		// Arrange
		CSharpSourceFile first = Source("src/nettiller/Acme/First.cs", "namespace Probe;\n\npublic class Old { }\n\npublic sealed class NetTillerOld { }\n\npublic sealed class NetTillerFresh { }\n\npublic partial class NetTillerPartial { }\n");
		CSharpSourceFile second = Source("src/nettiller/Acme/Second.cs", "namespace Probe;\n\npublic partial class NetTillerPartial { }\n");

		// Act
		IReadOnlyList<SourceViolation> violations = TypeNamePrefixRules.Check([first, second], ["src/nettiller/Acme"], [new("NetTillerOld", "src/nettiller/Acme")]);

		// Assert
		Assert.Equal(["NetTillerFresh", "NetTillerPartial"], violations.Select(static violation => violation.Detail.Split('\'')[1]));
		Assert.Equal([("src/nettiller/Acme/First.cs", 7), ("src/nettiller/Acme/First.cs", 9)], violations.Select(static violation => (violation.File, violation.Line)));
		Assert.All(violations, static violation => Assert.Equal("type-name-prefix", violation.Rule));
		Assert.All(violations, static violation => Assert.Contains("carries a product prefix", violation.Detail, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a grandfathered name that no source declares any more (the type was renamed, deleted or made internal) is reported, so the list shrinks with the code.
	/// </summary>
	[Fact]
	public void Check_OnAGrandfatheredNameThatIsNoLongerNeeded_ReportsTheStaleEntry()
	{
		// Arrange
		CSharpSourceFile file = Source("src/nettiller/Acme/First.cs", "namespace Probe; public sealed class NetTillerOld { } internal sealed class NetTillerNowInternal { } public sealed class Renamed { }");

		// Act
		IReadOnlyList<SourceViolation> violations = TypeNamePrefixRules.Check(
			[file],
			["src/nettiller/Acme"],
			[new("NetTillerOld", "src/nettiller/Acme"), new("NetTillerNowInternal", "src/nettiller/Acme"), new("NetTillerGone", "src/nettiller/Acme"), new("Renamed", "src/nettiller/Acme")]);

		// Assert
		Assert.Equal(["NetTillerNowInternal", "NetTillerGone", "Renamed"], violations.Select(static violation => violation.Detail.Split('\'')[1]));
		Assert.All(violations, static violation => Assert.Contains("is not needed any more", violation.Detail, StringComparison.Ordinal));
		Assert.All(violations, static violation => Assert.Contains("(src/nettiller/Acme)", violation.Detail, StringComparison.Ordinal));
		Assert.All(violations, static violation => Assert.Equal(0, violation.Line));
	}

	/// <summary>
	/// Verifies that an interface is grandfathered by its own name, with the letter I, and that a class of the same name without it is a different name.
	/// </summary>
	[Fact]
	public void Check_OnAnInterface_IsGrandfatheredByItsOwnName()
	{
		// Arrange
		CSharpSourceFile file = Source("src/nettiller/Acme/First.cs", "namespace Probe; public interface INetTillerThing { } public class NetTillerThing { }");

		// Act
		IReadOnlyList<SourceViolation> violations = TypeNamePrefixRules.Check([file], ["src/nettiller/Acme"], [new("INetTillerThing", "src/nettiller/Acme")]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("'NetTillerThing'", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a name is tolerated in the project that is listed for it and nowhere else: the same name declared in another project is reported as new at its own file, and a listed pair whose project no longer declares the
	/// name is reported as stale even when another project still does.
	/// </summary>
	[Fact]
	public void Check_OnTheSameNameInAnotherProject_ReportsItAndTheStalePair()
	{
		// Arrange
		CSharpSourceFile listed = Source("src/nettiller/Acme/Old.cs", "namespace Probe;\n\npublic sealed class NetTillerOld { }\n");
		CSharpSourceFile other = Source("src/nettiller/Other/Old.cs", "namespace Probe;\n\npublic sealed class NetTillerOld { }\n");
		string[] folders = ["src/nettiller/Acme", "src/nettiller/Other"];

		// Act
		IReadOnlyList<SourceViolation> both = TypeNamePrefixRules.Check([listed, other], folders, [new("NetTillerOld", "src/nettiller/Acme")]);
		IReadOnlyList<SourceViolation> moved = TypeNamePrefixRules.Check([other], folders, [new("NetTillerOld", "src/nettiller/Acme")]);

		// Assert
		SourceViolation added = Assert.Single(both);
		Assert.Equal("src/nettiller/Other/Old.cs", added.File);
		Assert.Contains("'NetTillerOld' carries a product prefix", added.Detail, StringComparison.Ordinal);
		Assert.Equal(2, moved.Count);
		Assert.Equal("src/nettiller/Other/Old.cs", moved[0].File);
		Assert.Contains("'NetTillerOld' (src/nettiller/Acme) is not needed any more", moved[1].Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the same name tolerated in two projects is two rows: each is needed by its own project, and a third project that declares it too is reported.
	/// </summary>
	[Fact]
	public void Check_OnANameListedForTwoProjects_ToleratesBothAndOnlyThose()
	{
		// Arrange
		CSharpSourceFile first = Source("src/nettiller/Acme/Old.cs", "namespace Probe; public sealed class NetTillerOld { }");
		CSharpSourceFile second = Source("src/nettiller/Other/Old.cs", "namespace Probe; public sealed class NetTillerOld { }");
		CSharpSourceFile third = Source("src/nettiller/Third/Old.cs", "namespace Probe; public sealed class NetTillerOld { }");
		string[] folders = ["src/nettiller/Acme", "src/nettiller/Other", "src/nettiller/Third"];
		GrandfatheredName[] listed = [new("NetTillerOld", "src/nettiller/Acme"), new("NetTillerOld", "src/nettiller/Other")];

		// Act
		IReadOnlyList<SourceViolation> quiet = TypeNamePrefixRules.Check([first, second], folders, listed);
		IReadOnlyList<SourceViolation> extra = TypeNamePrefixRules.Check([first, second, third], folders, listed);

		// Assert
		Assert.Empty(quiet);
		Assert.Equal(["src/nettiller/Third/Old.cs"], extra.Select(static violation => violation.File));
	}

	/// <summary>
	/// Verifies how the project of a file is found: the longest listed folder that holds it, a folder only when it ends at a path boundary, and nothing for a file outside every folder.
	/// </summary>
	/// <param name="path">The repository-relative path of the file.</param>
	/// <param name="expected">The folder that the file belongs to, or <see langword="null"/>.</param>
	[Theory]
	[InlineData("src/nettiller/Workflow/Steps/Steps.cs", "src/nettiller/Workflow/Steps")]
	[InlineData("src/nettiller/Workflow/Options/Options.cs", "src/nettiller/Workflow")]
	[InlineData("src/nettiller/Workflow/Workflow.cs", "src/nettiller/Workflow")]
	[InlineData("src/nettiller/WorkflowExtra/Extra.cs", null)]
	[InlineData("src/nettiller/Workflow", null)]
	[InlineData("src/nettiller/Other/Other.cs", null)]
	public void ProjectFolderOf_OnAPath_FindsTheLongestFolderAtAPathBoundary(string path, string? expected)
	{
		// Arrange
		string[] folders = ["src/nettiller/Workflow", "src/nettiller/Workflow/Steps"];

		// Act
		string? folder = TypeNamePrefixRules.ProjectFolderOf(path, folders);

		// Assert
		Assert.Equal(expected, folder);
	}

	/// <summary>
	/// Verifies the list itself: sorted by name and then by folder in ordinal order, without a repeated pair, every folder under the product, a name that sits in two projects listed once for each, and the pairs that the rule is
	/// known to cover written as literals.
	/// </summary>
	[Fact]
	public void Grandfathered_ShouldBeSortedUniqueAndHoldTheKnownPairs()
	{
		// Arrange
		(string Name, string Folder)[] pairs = [.. TypeNamePrefixRules.Grandfathered.Select(static entry => (entry.Name, entry.Folder))];

		// Act
		(string Name, string Folder)[] sorted = [.. pairs.Distinct().OrderBy(static pair => pair.Name, StringComparer.Ordinal).ThenBy(static pair => pair.Folder, StringComparer.Ordinal)];

		// Assert
		Assert.Equal(sorted, pairs);
		Assert.All(pairs, static pair => Assert.StartsWith("src/nettiller/", pair.Folder, StringComparison.Ordinal));
		Assert.Contains(("INetTillerBuilder", "src/nettiller/Core"), pairs);
		Assert.Contains(("NetTillerOptions", "src/nettiller/Core"), pairs);
		Assert.Contains(("NetTillerFailure", "src/nettiller/Workflow/Abstractions"), pairs);
		Assert.Contains(("NetTillerFailure", "src/nettiller/DTFx/Abstractions"), pairs);
		Assert.Equal(2, pairs.Count(static pair => pair.Name == "NetTillerRollbackOutcome"));
	}

	/// <summary>
	/// Verifies, on the tree, that every public type with a product prefix is grandfathered, that no grandfathered name is stale, and that the rule reads what it should: the interface of the builder and the options type are found.
	/// </summary>
	[Fact]
	public void PublicTypes_OnTheTree_ShouldCarryNoProductPrefixExceptTheGrandfatheredNames()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files =
		[
			.. RepositoryFiles.Enumerate(root, FeatureVerbRules.SCAN_ROOT)
				.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
				.Select(path => CSharpSourceFile.Load(root, path)),
		];

		string[] folders = [.. RepositoryFiles.Enumerate(root, FeatureVerbRules.SCAN_ROOT).Where(static path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)).Select(static path => path[..path.LastIndexOf('/')])];

		// Act
		IReadOnlyList<SourceViolation> violations = TypeNamePrefixRules.Check(files, folders, TypeNamePrefixRules.Grandfathered);
		IReadOnlyList<string> found = TypeNamePrefixRules.FindPrefixedTypes(files);

		// Assert
		Assert.Contains("INetTillerBuilder", found);
		Assert.Contains("NetTillerOptions", found);
		Assert.Contains("src/nettiller/Core", folders);
		Assert.Contains("src/nettiller/DTFx/Abstractions", folders);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Public types with a product prefix that are not grandfathered, and grandfathered names that are stale", [.. violations.Select(static violation => violation.ToString())]));
	}

	private static CSharpSourceFile Source(string path, string text) => CSharpSourceFile.Parse(path, text);
}
