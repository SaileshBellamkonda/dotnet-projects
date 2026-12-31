// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.Lode.Generators;

/// <summary>
/// Tests of the serializer metadata and the registry listing that <see cref="LodeSerializerGenerator"/> writes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GeneratorTests
{
	/// <summary>Records and classes get metadata that round-trips.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-001")]
	public void RecordsAndClasses_ShouldRoundTrip()
	{
		string text = GeneratorHarness.Execute("""
			public sealed record Item(string Name, int Count = 2, int? Port = null);

			public sealed class Box
			{
				public string Label { get; set; } = "none";

				public int Size { get; init; } = 7;

				public required string Owner { get; init; }

				public Item? Inner { get; set; }

				public int Area => Size * 2;
			}

			[LodeSerializable(typeof(Item))]
			[LodeSerializable(typeof(Box))]
			public sealed partial class Context : LodeSerializerContext;

			public static class Probe
			{
				public static string Run()
				{
					var context = Context.Default;
					var item = LodeSerializer.Deserialize<Item>("name: \"a\""u8, context).Value!;
					var box = LodeSerializer.Deserialize<Box>("owner: \"me\""u8, context).Value!;
					var full = LodeSerializer.Deserialize<Box>("label: \"l\"; size: 1; owner: \"o\"; inner: {name: \"n\"; count: 1}"u8, context).Value!;
					var again = LodeSerializer.Deserialize<Box>(LodeSerializer.Serialize(full, context), context).Value!;
					return $"{item.Name},{item.Count},{item.Port}|{box.Label},{box.Size},{box.Owner},{box.Inner}|{again.Label},{again.Size},{again.Owner},{again.Inner!.Name}";
				}
			}
			""");

		Assert.Equal("a,2,|none,7,me,|l,1,o,n", text);
	}

	/// <summary>Types that members reach get metadata without being listed.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-002")]
	public void ReachedTypes_ShouldHaveMetadata()
	{
		string text = GeneratorHarness.Execute("""
			public sealed record Leaf(int V);

			public sealed record Root(Leaf One, List<Leaf> Many, int[] Numbers, Dictionary<string, Leaf?> Named, int? Maybe);

			[LodeSerializable(typeof(Root))]
			public sealed partial class Context : LodeSerializerContext;

			public static class Probe
			{
				public static string Run()
				{
					var context = new Context();
					var bytes = LodeSerializer.Serialize(new Root(new(1), [new(2)], [3], new() { ["a"] = null }, null), context);
					var read = LodeSerializer.Deserialize<Root>(bytes, context).Value!;
					bool all = context.GetTypeInfo<Leaf>() is not null && context.GetTypeInfo<List<Leaf>>() is not null
						&& context.GetTypeInfo<int[]>() is not null && context.GetTypeInfo<Dictionary<string, Leaf?>>() is not null
						&& context.GetTypeInfo<int?>() is not null;
					return $"{all},{read.One.V},{read.Many[0].V},{read.Numbers[0]},{read.Named["a"] is null},{read.Maybe is null}";
				}
			}
			""");

		Assert.Equal("True,1,2,3,True,True", text);
	}

	/// <summary>The generated code uses no reflection.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-003")]
	public void GeneratedCode_ShouldUseNoReflection()
	{
		(Compilation output, GeneratorDriverRunResult result) = GeneratorHarness.Run(Samples.SHAPES);

		Assert.NotEmpty(result.GeneratedTrees);
		string code = string.Concat(result.GeneratedTrees.Select(t => t.GetText(TestContext.Current.CancellationToken).ToString()));
		Assert.DoesNotContain("System.Reflection", code, StringComparison.Ordinal);
		Assert.DoesNotContain("Activator", code, StringComparison.Ordinal);
		Assert.DoesNotContain("Type.GetType", code, StringComparison.Ordinal);
		Assert.DoesNotContain(output.GetDiagnostics(TestContext.Current.CancellationToken), d => d.Id.StartsWith("IL", StringComparison.Ordinal));
	}

	/// <summary>An unrelated change leaves the serializer outputs cached.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-004")]
	public void UnrelatedChange_ShouldLeaveTheOutputsCached()
	{
		CSharpCompilation compilation = GeneratorHarness.Compile(Samples.SHAPES);
		GeneratorDriver driver = CSharpGeneratorDriver.Create(
			[new LodeSerializerGenerator().AsSourceGenerator()],
			driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

		driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
		driver = driver.RunGenerators(compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("public class Other;", cancellationToken: TestContext.Current.CancellationToken)), TestContext.Current.CancellationToken);
		GeneratorRunResult result = driver.GetRunResult().Results[0];

		var outputs = result.TrackedOutputSteps.SelectMany(s => s.Value).SelectMany(s => s.Outputs).ToList();
		Assert.NotEmpty(outputs);
		Assert.All(outputs, o => Assert.Equal(IncrementalStepRunReason.Cached, o.Reason));
	}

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
		Assert.Contains("Value", diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan), StringComparison.Ordinal);
		Assert.Null(result.Results[0].Exception);
	}

	/// <summary>The sample of the guide compiles, binds and accepts the read alias.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-006")]
	public void PolymorphicSample_ShouldRoundTrip()
		=> Assert.Equal("Drawing { Name = wheel, Shape = Circle { R = 2.5 } }|name: \"wheel\" shape: @Circle({   r: 2.5 }) ", GeneratorHarness.Execute(Samples.SHAPES));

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
		Assert.StartsWith("Lode", diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan), StringComparison.Ordinal);
		Assert.Null(result.Results[0].Exception);
	}

	/// <summary>The listing is the text of the guide; a tab of the literal stands for its two spaces.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-008")]
	public void Listing_ShouldEqualTheGuideExample()
		=> Assert.Equal(
			"""
			%lode 1

			"Contoso.Shapes.Shape" {
				default: "Circle"
				tags {
					"Circle" {
						type: "Contoso.Shapes.Circle"
						payload: "record"
						aliases: [
							"Disc"
						]
					}
					"Rect" {
						type: "Contoso.Shapes.Rect"
						payload: "record"
					}
				}
			}

			""".ReplaceLineEndings("\n").Replace("\t", "  ", StringComparison.Ordinal),
			GeneratorHarness.Listing(Samples.SHAPES));

	/// <summary>Bases, tags and aliases are sorted, and absent keys are left out.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-009")]
	public void Listing_ShouldBeSorted()
		=> Assert.Equal(
			"""
			%lode 1

			"Contoso.First" {
				tags {
					"Id" {
						type: "Contoso.Id"
						payload: "newtype"
					}
				}
			}

			"Contoso.Second" {
				default: "zeta"
				tags {
					"Off" {
						type: "Contoso.Off"
						payload: "unit"
					}
					"zeta" {
						type: "Contoso.Z"
						payload: "record"
						aliases: [
							"b"
							"y"
						]
					}
				}
			}

			""".ReplaceLineEndings("\n").Replace("\t", "  ", StringComparison.Ordinal),
			GeneratorHarness.Listing(Samples.ORDERED));

	/// <summary>The listing reads as a data document.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-010")]
	public void Listing_ShouldReadAsLode()
	{
		byte[] utf8 = System.Text.Encoding.UTF8.GetBytes(GeneratorHarness.Listing(Samples.ORDERED));

		LodeReadResult result = new Utf8LodeReader(utf8).ReadDocument();

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(result.Document);
	}

	/// <summary>Keyword member names, inherited members, generic roots, equal type names and nested contexts compile and bind.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-001")]
	public void UnusualShapes_ShouldRoundTrip()
	{
		string text = GeneratorHarness.Execute("""
			namespace A { public sealed record Item(int X); }

			namespace B { public sealed record Item(string Y); }

			namespace Probing
			{
				public class Parent
				{
					public int Id { get; set; }
				}

				public sealed class Child : Parent
				{
					public string @class { get; set; } = "";

					public int @event { get; init; }
				}

				public sealed record Box<T>(T Value);

				public sealed record Both(A.Item First, B.Item Second);

				public static partial class Outer
				{
					private sealed record Hidden(int N);

					[LodeSerializable(typeof(Hidden))]
					[LodeSerializable(typeof(Child))]
					[LodeSerializable(typeof(Box<int>))]
					[LodeSerializable(typeof(Box<string>))]
					[LodeSerializable(typeof(Both))]
					private sealed partial class Context : LodeSerializerContext;

					public static string Run()
					{
						var context = Context.Default;
						string Write<T>(T value) => Encoding.UTF8.GetString(LodeSerializer.Serialize(value, context)).Replace("\r", "").Replace("\n", " ");
						var child = LodeSerializer.Deserialize<Child>("id: 1; class: \"c\"; event: 2"u8, context).Value!;
						return $"{child.Id},{child.@class},{child.@event}|{Write(new Box<int>(1))}|{Write(new Box<string>("s"))}|{Write(new Both(new(1), new("y")))}|{Write(new Hidden(3))}";
					}
				}
			}

			public static class Probe
			{
				public static string Run() => Probing.Outer.Run();
			}
			""");

		Assert.Equal("1,c,2|value: 1 |value: \"s\" |first: {   x: 1 } second: {   y: \"y\" } |n: 3 ", text);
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

	/// <summary>Enum members get a name table and round-trip.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-015")]
	public void Enums_ShouldRoundTripTheirNames()
	{
		const string SOURCE = """
			public enum Color : byte { Red, DarkBlue, @event }

			public sealed record Paint(Color C, Color? N, List<Color> L, Dictionary<string, Color> M);

			[LodeSerializable(typeof(Paint))]
			public sealed partial class Context : LodeSerializerContext;

			public static class Probe
			{
				public static string Run()
				{
					var context = Context.Default;
					var read = LodeSerializer.Deserialize<Paint>("c: \"DarkBlue\"; n: \"event\"; l: [\"Red\"]; m: {x: \"DarkBlue\"}"u8, context).Value!;
					return Encoding.UTF8.GetString(LodeSerializer.Serialize(read, context)).Replace("\r", "").Replace("\n", " ");
				}
			}
			""";

		Assert.Equal("c: \"DarkBlue\" n: \"event\" l: [   \"Red\" ] m: {   x: \"DarkBlue\" } ", GeneratorHarness.Execute(SOURCE));
		(_, GeneratorDriverRunResult result) = GeneratorHarness.Run(SOURCE);
		string code = string.Concat(result.GeneratedTrees.Select(t => t.GetText(TestContext.Current.CancellationToken).ToString()));
		Assert.DoesNotContain("System.Enum", code, StringComparison.Ordinal);
		Assert.DoesNotContain("Enum.", code, StringComparison.Ordinal);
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

	/// <summary>char, DateTime and set members get metadata and round-trip.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-017")]
	public void CharsDateTimesAndSets_ShouldRoundTrip()
	{
		string text = GeneratorHarness.Execute("""
			public sealed record Item(int X);

			public sealed record All(char C, char? N, DateTime At, DateTime? Then, HashSet<int> A, ISet<string> B, IReadOnlySet<Item> D);

			[LodeSerializable(typeof(All))]
			public sealed partial class Context : LodeSerializerContext;

			public static class Probe
			{
				public static string Run()
				{
					var context = Context.Default;
					var read = LodeSerializer.Deserialize<All>("c: \"a\"; n: \"b\"; at: 2026-12-12T09:30:00Z; then: null; a: [1]; b: [\"x\"]; d: [{x: 2}]"u8, context).Value!;
					bool all = context.GetTypeInfo<char>() is not null && context.GetTypeInfo<DateTime?>() is not null
						&& context.GetTypeInfo<HashSet<int>>() is not null && context.GetTypeInfo<ISet<string>>() is not null
						&& context.GetTypeInfo<IReadOnlySet<Item>>() is not null && context.GetTypeInfo<Item>() is not null;
					return all + " " + Encoding.UTF8.GetString(LodeSerializer.Serialize(read, context)).Replace("\r", "").Replace("\n", " ");
				}
			}
			""");

		Assert.Equal("True c: \"a\" n: \"b\" at: 2026-12-12T09:30:00Z then: null a: [   1 ] b: [   \"x\" ] d: [   {     x: 2   } ] ", text);
	}

	/// <summary>Dictionaries with the supported key types and a flags member compile and round-trip.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-018")]
	public void DictionaryKeys_ShouldRoundTrip()
	{
		string text = GeneratorHarness.Execute("""
			public enum Color { Red }

			[Flags] public enum Bits { One = 1, Two = 2 }

			public sealed record All(Dictionary<Color, int> A, Dictionary<int, int> B, Dictionary<char, int> C, Dictionary<Guid, int> D, Bits E);

			[LodeSerializable(typeof(All))]
			public sealed partial class Context : LodeSerializerContext;

			public static class Probe
			{
				public static string Run()
				{
					var context = Context.Default;
					var read = LodeSerializer.Deserialize<All>("a: {Red: 1}; b: {\"2\": 1}; c: {x: 1}; d: {}; e: [\"Two\"]"u8, context).Value!;
					return Encoding.UTF8.GetString(LodeSerializer.Serialize(read, context)).Replace("\r", "").Replace("\n", " ");
				}
			}
			""");

		Assert.Equal("a: {   Red: 1 } b: {   \"2\": 1 } c: {   x: 1 } d: {} e: [   \"Two\" ] ", text);
	}

	/// <summary>Every collection, map and further type compiles without reflection.</summary>
	/// <param name="value">The type whose probe runs.</param>
	[Theory]
	[Trait("Case", "TC-GEN-019")]
	[Trait("Case", "TC-GEN-020")]
	[InlineData("LinkedList<int>")]
	[InlineData("Regex")]
	public void CollectionsAndOtherTypes_ShouldCompileWithoutReflection(string value)
		=> Assert.StartsWith("ok ", BindingProbe.Read(value, value == "Regex" ? "v: \"a\"" : "v: [1]"), StringComparison.Ordinal);
}
