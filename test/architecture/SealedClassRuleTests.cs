// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>Proves that every public class under <c>src/</c> is sealed, abstract, static or listed, and that the rule sees what it must.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SealedClassRuleTests
{
	private static readonly Lazy<IReadOnlyList<(string Name, string Path)>> _openClasses = new(static () =>
	{
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		return SealedClassRules.OpenClasses(RepositoryFiles.Enumerate(root, "src")
			.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(path => (path, RepositoryFiles.ReadText(root, path) ?? string.Empty)));
	});

	[Fact]
	public void PublicClasses_AreSealedUnlessListed()
	{
		HashSet<string> allowed = [.. SealedClassRules.Allowances.Select(static allowance => allowance.Name)];

		List<string> findings = [.. _openClasses.Value.Where(type => !allowed.Contains(type.Name)).Select(static type => $"{type.Name} ({type.Path})")];

		Assert.True(findings.Count == 0, ViolationMessage.Describe("Public classes that are neither sealed nor listed in SealedClassRules.Allowances", findings));
	}

	[Fact]
	public void EveryAllowance_StillNamesAnOpenClass()
	{
		HashSet<string> open = [.. _openClasses.Value.Select(static type => type.Name)];

		Assert.All(SealedClassRules.Allowances, allowance => Assert.Contains(allowance.Name, open));
	}

	[Theory]
	[InlineData("public class Open { }")]
	[InlineData("public partial class Open { }")]
	[InlineData("public unsafe class Open<T> { }")]
	[InlineData("public sealed class Outer { public class Open { } }")]
	public void Control_AnOpenClass_IsFound(string source)
	{
		(string name, _) = Assert.Single(SealedClassRules.OpenClasses([("src/product/File.cs", source)]));

		Assert.Equal("Open", name);
	}

	[Theory]
	[InlineData("src/product/File.cs", "public sealed class Closed { }")]
	[InlineData("src/product/File.cs", "public abstract class Closed { }")]
	[InlineData("src/product/File.cs", "public static partial class Closed { }")]
	[InlineData("src/product/File.cs", "public record Closed;")]
	[InlineData("src/product/File.cs", "public class ClosedException : System.Exception { }")]
	[InlineData("src/product/File.cs", "internal class Closed { }")]
	[InlineData("src/product/File.cs", "internal sealed class Outer { public class Closed { } }")]
	[InlineData("src/product/File.cs", "// public class Closed")]
	[InlineData("src/workflow/Ui/View.razor.cs", "public partial class Closed { }")]
	public void Control_AClosedClass_IsNotFound(string path, string source)
		=> Assert.Empty(SealedClassRules.OpenClasses([(path, source)]));

	[Fact]
	public void Control_APartialClassSealedInOnePart_IsNotFound()
		=> Assert.Empty(SealedClassRules.OpenClasses(
		[
			("src/product/A.cs", "namespace N; public partial class Closed { }"),
			("src/product/B.cs", "namespace N; public sealed partial class Closed { }"),
		]));
}
