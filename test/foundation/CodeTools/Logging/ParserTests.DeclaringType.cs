// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

public sealed partial class ParserTests
{
	#region The declaring type

	/// <summary>
	/// The declaration keyword of the type is copied into the generated <c>partial</c> declaration; its other modifiers are not.
	/// </summary>
	[Theory]
	[InlineData("", "class")]
	[InlineData("", "struct")]
	[InlineData("", "record")]
	[InlineData("", "record struct")]
	[InlineData("readonly", "struct")]
	[InlineData("sealed", "class")]
	[InlineData("abstract", "class")]
	[InlineData("sealed", "record")]
	[InlineData("readonly", "record struct")]
	public void Generate_DeclaringTypeKeyword_IsCopied(string modifiers, string keyword)
	{
		// Arrange
		string source = LogSource.Wrap($$"""
			public {{modifiers}} partial {{keyword}} Holder
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public static partial void Hello(ILogger logger, string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("\npartial " + keyword + " Holder\n", generated, StringComparison.Ordinal);
		Assert.True(run.GeneratedSources.ContainsKey("Holder.LocalizedLog.g.cs"));
	}

	/// <summary>
	/// Every enclosing type is wrapped in its own <c>partial</c> declaration, with the keyword it was declared with.
	/// </summary>
	[Fact]
	public void Generate_NestedTypes_AreWrappedOutermostFirst()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public partial class Outer
			{
				public partial struct Middle
				{
					public partial record Inner
					{
						public partial record struct Innermost
						{
							[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
							public static partial void Hello(ILogger logger, string name);
						}
					}
				}
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		int outer = generated.IndexOf("partial class Outer\n", StringComparison.Ordinal);
		int middle = generated.IndexOf("partial struct Middle\n", StringComparison.Ordinal);
		int inner = generated.IndexOf("partial record Inner\n", StringComparison.Ordinal);
		int innermost = generated.IndexOf("partial record struct Innermost\n", StringComparison.Ordinal);
		Assert.True(outer >= 0 && outer < middle && middle < inner && inner < innermost, generated);
		Assert.True(run.GeneratedSources.ContainsKey("Outer+Middle+Inner+Innermost.LocalizedLog.g.cs"), string.Join(", ", run.GeneratedSources.Keys));
	}

	/// <summary>
	/// Every opening brace of the wrappers has a closing one, however deep the nesting and the namespace.
	/// </summary>
	[Fact]
	public void Generate_NestedTypesInANamespace_BalanceTheirBraces()
	{
		// Arrange
		string source = LogSource.Wrap("""
			namespace Company.Product
			{
				public partial class Outer
				{
					public partial class Inner
					{
						[LocalizedLoggerMessage(LogLevel.Information, "Hello.")]
						public static partial void Hello(ILogger logger);
					}
				}
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		IReadOnlyList<string> lines = GeneratedText.Lines(RunAssert.OnlySource(run));
		Assert.Equal(lines.Count(line => line == "{"), lines.Count(line => line == "}"));
		Assert.True(lines.Count(line => line == "{") >= 3);
	}

	/// <summary>
	/// A <c>ref struct</c> can declare logging methods, and its generated part is a <c>ref struct</c> as well.
	/// </summary>
	[Fact]
	public void Generate_RefStructDeclaringType_Compiles()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public ref partial struct Holder
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public static partial void Hello(ILogger logger, string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
	}

	/// <summary>
	/// A file-local type cannot be completed by a part in the generated file, so it is reported instead of failing the generator,
	/// which would have taken the output of every other logging method of the project with it.
	/// </summary>
	[Fact]
	public void Generate_FileLocalDeclaringType_IsReportedAndDoesNotStopTheOtherTypes()
	{
		// Arrange
		string source = LogSource.Wrap("""
			file static partial class Hidden
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hidden {Name}.")]
				public static partial void Hello(ILogger logger, string name);
			}

			public static partial class Visible
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Visible {Name}.")]
				public static partial void Hello(ILogger logger, string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		List<string> expected = ["GBLOG006"];
		Assert.Equal(expected, run.GeneratorDiagnosticIds);
		Assert.Equal("Visible.LocalizedLog.g.cs", Assert.Single(run.GeneratedSources.Keys));
	}

	/// <summary>
	/// The type parameters of a generic declaring type are repeated, and a method can use them.
	/// </summary>
	[Fact]
	public void Generate_GenericDeclaringType_RepeatsTheTypeParameters()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public static partial class Outer<T>
			{
				public static partial class Inner<TKey, TValue>
				{
					[LocalizedLoggerMessage(LogLevel.Information, "Hello {Item} {Key} {Value}.")]
					public static partial void Hello(ILogger logger, T item, TKey key, TValue value);
				}
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("partial class Outer<T>\n", generated, StringComparison.Ordinal);
		Assert.Contains("partial class Inner<TKey, TValue>\n", generated, StringComparison.Ordinal);
		Assert.Contains("T item, TKey key, TValue value", generated, StringComparison.Ordinal);
		Assert.True(run.GeneratedSources.ContainsKey("Outer`1+Inner`2.LocalizedLog.g.cs"), string.Join(", ", run.GeneratedSources.Keys));
	}

	/// <summary>
	/// A type in the global namespace is not wrapped in a namespace.
	/// </summary>
	[Fact]
	public void Generate_GlobalNamespaceType_HasNoNamespaceDeclaration()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello.")]
			public static partial void Hello(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.DoesNotContain("namespace ", generated, StringComparison.Ordinal);
		Assert.Contains("\npartial class Log\n", generated, StringComparison.Ordinal);
		Assert.True(run.GeneratedSources.ContainsKey("Log.LocalizedLog.g.cs"));
	}

	/// <summary>
	/// A type in a namespace is wrapped in that namespace, including a file-scoped one.
	/// </summary>
	[Theory]
	[InlineData("namespace A.B.C { public static partial class Log { [LocalizedLoggerMessage(LogLevel.Information, \"Hello.\")] public static partial void Hello(ILogger logger); } }")]
	[InlineData("namespace A.B.C; public static partial class Log { [LocalizedLoggerMessage(LogLevel.Information, \"Hello.\")] public static partial void Hello(ILogger logger); }")]
	public void Generate_NamespacedType_IsWrappedInTheNamespace(string body)
	{
		// Arrange
		string source = LogSource.Wrap(body);

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("namespace A.B.C\n{\n    partial class Log\n", generated, StringComparison.Ordinal);
		Assert.True(run.GeneratedSources.ContainsKey("A.B.C.Log.LocalizedLog.g.cs"));
	}

	/// <summary>
	/// A type whose parts are in two files gets one merged output holding the methods of both.
	/// </summary>
	[Fact]
	public void Generate_PartialClassInTwoFiles_ProducesOneMergedOutput()
	{
		// Arrange
		string first = LogSource.Wrap("""
			namespace Company
			{
				public static partial class Log
				{
					[LocalizedLoggerMessage(LogLevel.Information, "First {Value}.")]
					public static partial void First(ILogger logger, int value);
				}
			}
			""");
		string second = LogSource.Wrap("""
			namespace Company
			{
				public static partial class Log
				{
					[LocalizedLoggerMessage(LogLevel.Warning, "Second {Value}.")]
					public static partial void Second(ILogger logger, int value);
				}
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run([first, second]);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Equal("Company.Log.LocalizedLog.g.cs", Assert.Single(run.GeneratedSources.Keys));
		Assert.Contains("public static partial void First(", generated, StringComparison.Ordinal);
		Assert.Contains("public static partial void Second(", generated, StringComparison.Ordinal);
		Assert.Equal(1, GeneratedText.Count(generated, "partial class Log\n"));
	}

	/// <summary>
	/// A namespace <c>A.B</c> with a class <c>C</c> and a namespace <c>A</c> with a class <c>B</c> nesting <c>C</c> could not
	/// share a hint name when written with dots only; the generator separates nested types with <c>+</c>.
	/// </summary>
	/// <remarks>
	/// The two shapes cannot live in one compilation (namespace <c>A.B</c> clashes with class <c>A.B</c>), so they run apart.
	/// </remarks>
	[Fact]
	public void GetHintName_NamespaceVersusNestedType_AreDistinct()
	{
		// Arrange
		string namespaced = LogSource.Wrap("""
			namespace A.B
			{
				public static partial class C
				{
					[LocalizedLoggerMessage(LogLevel.Information, "Hello.")]
					public static partial void Hello(ILogger logger);
				}
			}
			""");
		string nested = LogSource.Wrap("""
			namespace A
			{
				public static partial class B
				{
					public static partial class C
					{
						[LocalizedLoggerMessage(LogLevel.Information, "Hello.")]
						public static partial void Hello(ILogger logger);
					}
				}
			}
			""");

		// Act
		GeneratorRun namespacedRun = GeneratorHarness.Run(namespaced);
		GeneratorRun nestedRun = GeneratorHarness.Run(nested);

		// Assert
		RunAssert.Clean(namespacedRun);
		RunAssert.Clean(nestedRun);
		string namespacedName = Assert.Single(namespacedRun.GeneratedSources.Keys);
		string nestedName = Assert.Single(nestedRun.GeneratedSources.Keys);
		Assert.Equal("A.B.C.LocalizedLog.g.cs", namespacedName);
		Assert.Equal("A.B+C.LocalizedLog.g.cs", nestedName);
		Assert.NotEqual(namespacedName, nestedName);
	}

	/// <summary>
	/// A generic type and a non-generic type of the same name get different hint names.
	/// </summary>
	[Fact]
	public void GetHintName_GenericVersusNonGenericType_AreDistinct()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public static partial class Holder
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Plain.")]
				public static partial void Hello(ILogger logger);
			}

			public static partial class Holder<T>
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Generic.", ResourceKey = "Holder.Generic.Hello")]
				public static partial void Hello(ILogger logger);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Equal(2, run.GeneratedSources.Count);
		Assert.True(run.GeneratedSources.ContainsKey("Holder.LocalizedLog.g.cs"));
		Assert.True(run.GeneratedSources.ContainsKey("Holder`1.LocalizedLog.g.cs"));
	}

	/// <summary>
	/// Two types of the same name in different namespaces are generated separately, and distinct resource keys keep their
	/// translations apart.
	/// </summary>
	[Fact]
	public void Generate_SameTypeNameInTwoNamespaces_ProducesTwoOutputs()
	{
		// Arrange
		string source = LogSource.Wrap("""
			namespace One
			{
				public static partial class Log
				{
					[LocalizedLoggerMessage(LogLevel.Information, "Hello.", ResourceKey = "One.Hello")]
					public static partial void Hello(ILogger logger);
				}
			}

			namespace Two
			{
				public static partial class Log
				{
					[LocalizedLoggerMessage(LogLevel.Information, "Hello.", ResourceKey = "Two.Hello")]
					public static partial void Hello(ILogger logger);
				}
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Equal(2, run.GeneratedSources.Count);
		Assert.True(run.GeneratedSources.ContainsKey("One.Log.LocalizedLog.g.cs"));
		Assert.True(run.GeneratedSources.ContainsKey("Two.Log.LocalizedLog.g.cs"));
	}

	#endregion
}
