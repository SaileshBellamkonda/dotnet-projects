// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.Lode.Generators;

public sealed partial class GeneratorTests
{
	/// <summary>A member without a supported type is an error at the member.</summary>
	/// <param name="type">The type of the member.</param>
	[Theory]
	[Trait("Case", "TC-GEN-005")]
	[InlineData("object")]
	[InlineData("IntPtr")]
	public void UnsupportedMember_ShouldBeAnError(string type)
	{
		string source = $$"""
			public sealed record Bad({{type}} Value);

			[LodeSerializable(typeof(Bad))]
			public sealed partial class Context : LodeSerializerContext;
			""";

		(_, GeneratorDriverRunResult result) = GeneratorHarness.Run(source);

		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(("GBLD0701", DiagnosticSeverity.Error), (diagnostic.Id, diagnostic.Severity));
		// The diagnostic is reported in the source, so it has a tree.
		Assert.Contains("Value", diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan), StringComparison.Ordinal);
		Assert.Null(result.Results[0].Exception);
	}

	/// <summary>A registry that breaks a rule is a build error.</summary>
	/// <param name="declarations">The declarations that break the rule.</param>
	[Theory]
	[Trait("Case", "TC-GEN-007")]
	[InlineData("[LodePolymorphic][LodeDerivedType(typeof(string), \"S\")] public abstract record B;")]
	[InlineData("[LodePolymorphic][LodeDerivedType(typeof(D), \"a\")][LodeDerivedType(typeof(D), \"b\")] public abstract record B; public sealed record D(int X) : B;")]
	[InlineData("[LodePolymorphic][LodeDerivedType(typeof(D), \"a\")][LodeDerivedType(typeof(E), \"b\", ReadAliases = new[] { \"a\" })] public abstract record B; public sealed record D(int X) : B; public sealed record E(int X) : B;")]
	[InlineData("[LodePolymorphic][LodeDerivedType(typeof(D), \"date\")] public abstract record B; public sealed record D(int X) : B;")]
	[InlineData("[LodePolymorphic][LodeDerivedType(typeof(D), \"a\")][LodeDefaultType(typeof(E))] public abstract record B; public sealed record D(int X) : B; public sealed record E(int X) : B;")]
	[InlineData("[LodePolymorphic][LodeDerivedType(typeof(D), \"a\", IsNewtype = true)] public abstract record B; public sealed record D(int X, int Y) : B;")]
	[InlineData("public sealed record U; public sealed record B(U Slot);")]
	public void BrokenRegistry_ShouldBeAnError(string declarations)
	{
		string source = declarations + " [LodeSerializable(typeof(B))] public sealed partial class Context : LodeSerializerContext;";

		(_, GeneratorDriverRunResult result) = GeneratorHarness.Run(source);

		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(("GBLD0702", DiagnosticSeverity.Error), (diagnostic.Id, diagnostic.Severity));
		// The diagnostic is reported in the source, so it has a tree.
		Assert.StartsWith("Lode", diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan), StringComparison.Ordinal);
		Assert.Null(result.Results[0].Exception);
	}

	/// <summary>Two members with one key are not supported.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-005")]
	public void MembersWithOneKey_ShouldBeAnError()
	{
		(_, GeneratorDriverRunResult result) = GeneratorHarness.Run("""
			public sealed record Bad(int Name, int name);

			[LodeSerializable(typeof(Bad))]
			public sealed partial class Context : LodeSerializerContext;
			""");

		Assert.Equal("GBLD0701", Assert.Single(result.Diagnostics).Id);
	}

	/// <summary>Registries that disagree about a newtype, and a derived type that cannot be bound, are errors.</summary>
	/// <param name="declarations">The declarations that break the rule.</param>
	[Theory]
	[Trait("Case", "TC-GEN-007")]
	[InlineData("public interface I; public interface J; public sealed record D(int X) : I, J;"
		+ " [LodePolymorphic][LodeDerivedType(typeof(D), \"a\", IsNewtype = true)] public partial interface I;"
		+ " [LodePolymorphic][LodeDerivedType(typeof(D), \"b\")] public partial interface J;")]
	[InlineData("[LodePolymorphic][LodeDerivedType(typeof(D), \"a\")] public abstract record B; public sealed record D : B { public D(int x) { } public D(string y) { } }")]
	public void DisagreeingOrUnboundEntries_ShouldBeAnError(string declarations)
	{
		ArgumentNullException.ThrowIfNull(declarations);
		string root = declarations.Contains("interface I", StringComparison.Ordinal) ? "I" : "B";
		string source = declarations.Replace("public interface I; public interface J; ", string.Empty, StringComparison.Ordinal)
			+ $" [LodeSerializable(typeof({root}))] public sealed partial class Context : LodeSerializerContext;";

		(_, GeneratorDriverRunResult result) = GeneratorHarness.Run(source);

		Assert.Equal("GBLD0702", Assert.Single(result.Diagnostics).Id);
	}

	/// <summary>A broken registry of a referenced assembly is reported by the context that uses it.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-007")]
	public void BrokenRegistryOfAReference_ShouldBeAnError()
	{
		CSharpCompilation library = GeneratorHarness.Compile(
			"[LodePolymorphic][LodeDerivedType(typeof(D), \"date\")] public abstract record B; public sealed record D(int X) : B;");
		using MemoryStream image = new();
		Assert.True(library.Emit(image, cancellationToken: TestContext.Current.CancellationToken).Success);
		CSharpCompilation user = GeneratorHarness.Compile("[LodeSerializable(typeof(B))] public sealed partial class Context : LodeSerializerContext;")
			.AddReferences(MetadataReference.CreateFromImage(image.ToArray()));

		GeneratorDriver driver = CSharpGeneratorDriver.Create(new LodeSerializerGenerator()).RunGenerators(user, TestContext.Current.CancellationToken);

		Assert.Equal("GBLD0702", Assert.Single(driver.GetRunResult().Diagnostics).Id);
	}

	/// <summary>A dictionary key of an unsupported type is an error at the member.</summary>
	/// <param name="key">The type of the key.</param>
	[Theory]
	[Trait("Case", "TC-GEN-016")]
	[InlineData("Bits")]
	[InlineData("bool")]
	[InlineData("double")]
	[InlineData("DateTime")]
	[InlineData("Pair")]
	public void UnsupportedKey_ShouldBeAnError(string key)
	{
		string source = $$"""
			[Flags] public enum Bits { None, One }

			public sealed record Pair(int X);

			public sealed record Bad(Dictionary<{{key}}, int> Value);

			[LodeSerializable(typeof(Bad))]
			public sealed partial class Context : LodeSerializerContext;
			""";

		(_, GeneratorDriverRunResult result) = GeneratorHarness.Run(source);

		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal("GBLD0701", diagnostic.Id);
		// The diagnostic is reported in the source, so it has a tree.
		Assert.Contains("Value", diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan), StringComparison.Ordinal);
		Assert.Null(result.Results[0].Exception);
	}

	/// <summary>A sorted set needs elements that can be compared.</summary>
	/// <param name="member">The member type.</param>
	[Theory]
	[Trait("Case", "TC-GEN-019")]
	[InlineData("SortedSet<Plain>")]
	[InlineData("System.Collections.Immutable.ImmutableSortedSet<Plain>")]
	[InlineData("SortedSet<KeyValuePair<int, int>>")]
	[InlineData("SortedSet<byte[]>")]
	public void SortedSetOfIncomparable_ShouldBeAnError(string member)
	{
		string source = $$"""
			public sealed record Plain(int X);

			public sealed record Bad({{member}} Value);

			[LodeSerializable(typeof(Bad))]
			public sealed partial class Context : LodeSerializerContext;
			""";

		(_, GeneratorDriverRunResult result) = GeneratorHarness.Run(source);

		Assert.Equal("GBLD0701", Assert.Single(result.Diagnostics).Id);
	}
}
