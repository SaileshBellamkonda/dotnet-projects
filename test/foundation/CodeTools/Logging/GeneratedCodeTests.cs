// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests of the shape of the code the generator writes: it compiles without a single warning over a broad matrix of methods,
/// is marked as generated, refers to every type through <c>global::</c>, and never uses the framework generator's machinery.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class GeneratedCodeTests
{
	private const string MATRIX = """
		namespace Matrix
		{
			public static partial class StaticLog
			{
				[LocalizedLoggerMessage(1, LogLevel.Information, "Hello {Name}, you are {Age,3} years and {Score:N1} points.", EventName = "Greeted")]
				public static partial void Greeted(ILogger logger, string name, int age, double score);

				[LocalizedLoggerMessage(LogLevel.Warning, "Nullable {Count} {Text} {When:d}.")]
				public static partial void Nullables(ILogger? logger, int? count, string? text, DateTime? when);

				[LocalizedLoggerMessage("Dynamic {Value}.")]
				public static partial void Dynamic(ILogger logger, LogLevel level, Exception exception, int value);

				[LocalizedLoggerMessage(LogLevel.Information, "Price {Price:C}.", SkipEnabledCheck = true)]
				public static partial void Price(ILogger logger, decimal price, CultureInfo culture);

				[LocalizedLoggerMessage(LogLevel.Information, "Items {Items} {Names}.")]
				public static partial void Items(ILogger logger, IEnumerable<int> items, string[] names);

				[LocalizedLoggerMessage(LogLevel.Information, "Escaped {{braces}} {Value}.")]
				public static partial void Escaped(ILogger logger, int value);

				[LocalizedLoggerMessage(LogLevel.Information, "Keyword {event}.")]
				public static partial void Keyword(ILogger logger, string @event);

				[LocalizedLoggerMessage(LogLevel.Information, "Classified {Secret} {Plain}.")]
				public static partial void Classified(ILogger logger, [Secret] string secret, int plain, IRedactorProvider? redactors);

				[LocalizedLoggerMessage(LogLevel.Information, "Overload A.", ResourceKey = "StaticLog.Overload.A")]
				public static partial void Overload(ILogger logger);

				[LocalizedLoggerMessage(LogLevel.Information, "Overload B {Value}.", ResourceKey = "StaticLog.Overload.B")]
				public static partial void Overload(ILogger logger, int value);

				[LocalizedLoggerMessage(LogLevel.Information, "In {Value}.")]
				public static partial void InParam(ILogger logger, in DateTime value);

				[LocalizedLoggerMessage(LogLevel.Information, "Ref {Count} {Text}.")]
				public static partial void RefParams(ILogger logger, ref int count, ref readonly string text);

				[LocalizedLoggerMessage(LogLevel.Debug, "Plain.")]
				internal static partial void Plain(ILogger logger);
			}

			public static partial class ExtensionLog
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Greeting {Name}.")]
				public static partial void Greeting(this ILogger logger, string name);
			}

			public sealed partial class FieldService
			{
				private readonly ILogger _logger;

				public FieldService(ILogger logger)
				{
					_logger = logger;
				}

				[LocalizedLoggerMessage(LogLevel.Information, "Field service wrote {Value}.")]
				public partial void Write(int value);
			}

			public sealed partial class PrimaryService(ILogger logger, IRedactorProvider redactors)
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Primary service wrote {Secret}.")]
				public partial void Write([Secret] string secret);
			}

			public partial struct StructService
			{
				public ILogger? Logger;

				[LocalizedLoggerMessage(LogLevel.Information, "Struct service wrote {Value}.")]
				public partial void Write(int value);
			}

			public partial record RecordService(ILogger Logger)
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Record service wrote {Value}.")]
				public partial void Write(int value);
			}

			public partial record struct RecordStructService(ILogger Logger)
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Record struct service wrote {Value}.")]
				public partial void Write(int value);
			}

			public static partial class Outer<T>
			{
				public static partial class Inner
				{
					[LocalizedLoggerMessage(LogLevel.Information, "Generic wrote {Value}.")]
					public static partial void Write(ILogger logger, T value);
				}
			}
		}

		public static partial class GlobalLog
		{
			[LocalizedLoggerMessage(LogLevel.Information, "Global {Value}.")]
			public static partial void Hello(ILogger logger, int value);
		}
		""";

	private static readonly (string Path, string Text)[] _translations =
	[
		("/src/Resources/LogMessages.de.resx", ResxText.Create(
			("StaticLog.Greeted", "Hallo {name}, du bist {Age,3} Jahre alt und hast {Score:N1} Punkte."),
			("StaticLog.Price", "Preis {Price:C}."),
			("StaticLog.Items", "Elemente {Items} {Names}."),
			("StaticLog.Keyword", "Schlüsselwort {event}."),
			("StaticLog.Classified", "Klassifiziert {Secret} {Plain}."),
			("PrimaryService.Write", "Primärdienst schrieb {Secret}."),
			("Outer.Inner.Write", "Generisch schrieb {Value}."))),
		("/src/Resources/LogMessages.de-AT.resx", ResxText.Create(
			("StaticLog.Greeted", "Servus {Name}, du bist {Age,3} Jahre alt und hast {Score:N1} Punkte."))),
		("/src/Resources/LogMessages.fr-FR.resx", ResxText.Create(
			("ExtensionLog.Greeting", "Bonjour {Name}."),
			("GlobalLog.Hello", "Mondial {Value}."))),
	];

	private static readonly Lazy<GeneratorRun> _matrix = new(() => GeneratorHarness.RunFiles([("/src/Matrix.cs", LogSource.WithClassification(MATRIX))], _translations));

	#region Compiles without a single warning

	/// <summary>
	/// Every kind of method, with translations in three cultures, compiles without a warning or an error and without the
	/// generator reporting anything.
	/// </summary>
	[Fact]
	public void Matrix_WithTranslations_CompilesWithoutWarnings()
	{
		// Arrange & Act
		GeneratorRun run = _matrix.Value;

		// Assert
		RunAssert.Clean(run);
		Assert.Equal(0, GeneratedSyntax.SyntaxErrors(run));
	}

	/// <summary>
	/// The same methods without any translation compile without a warning or an error too.
	/// </summary>
	[Fact]
	public void Matrix_WithoutTranslations_CompilesWithoutWarnings()
	{
		// Arrange & Act
		GeneratorRun run = GeneratorHarness.RunFiles([("/src/Matrix.cs", LogSource.WithClassification(MATRIX))], []);

		// Assert
		RunAssert.Clean(run);
	}

	#endregion

	#region The shape of every file

	/// <summary>
	/// One file is written for each declaring type, named after its metadata name.
	/// </summary>
	[Fact]
	public void Matrix_WritesOneFilePerDeclaringType()
	{
		// Arrange
		List<string> expected =
		[
			"GlobalLog.LocalizedLog.g.cs",
			"Matrix.ExtensionLog.LocalizedLog.g.cs",
			"Matrix.FieldService.LocalizedLog.g.cs",
			"Matrix.Outer`1+Inner.LocalizedLog.g.cs",
			"Matrix.PrimaryService.LocalizedLog.g.cs",
			"Matrix.RecordService.LocalizedLog.g.cs",
			"Matrix.RecordStructService.LocalizedLog.g.cs",
			"Matrix.StaticLog.LocalizedLog.g.cs",
			"Matrix.StructService.LocalizedLog.g.cs",
		];

		// Act
		List<string> names = [.. _matrix.Value.GeneratedSources.Keys.OrderBy(name => name, StringComparer.Ordinal)];

		// Assert
		Assert.Equal(expected, names);
	}

	/// <summary>
	/// Every file begins with the auto-generated marker and enables nullable annotations.
	/// </summary>
	[Fact]
	public void Matrix_EveryFile_StartsWithTheAutoGeneratedMarkerAndEnablesNullable()
	{
		// Arrange & Act
		IReadOnlyDictionary<string, string> sources = _matrix.Value.GeneratedSources;

		// Assert
		Assert.NotEmpty(sources);
		Assert.All(sources, pair => Assert.StartsWith("// <auto-generated/>\n#nullable enable\n", pair.Value, StringComparison.Ordinal));
	}

	/// <summary>
	/// Nothing is written with <c>LoggerMessage.Define</c> or with the names the framework's generator uses.
	/// </summary>
	[Fact]
	public void Matrix_DoesNotUseTheFrameworkGeneratorsMachinery()
	{
		// Arrange & Act
		string all = _matrix.Value.AllGeneratedSource;

		// Assert
		Assert.DoesNotContain("LoggerMessage.Define", all, StringComparison.Ordinal);
		Assert.DoesNotContain("LoggerMessage", all, StringComparison.Ordinal);
		Assert.DoesNotContain("__LoggerMessageGenerator", all, StringComparison.Ordinal);
		Assert.False(StructNameRegex().IsMatch(all), "A generated identifier ends in Struct.");
	}

	/// <summary>
	/// Every member the generator adds to a type carries <c>GeneratedCodeAttribute</c> naming the generator.
	/// </summary>
	[Fact]
	public void Matrix_EveryGeneratedMember_CarriesGeneratedCodeAttribute()
	{
		// Arrange & Act
		IReadOnlyList<string> missing = GeneratedSyntax.MembersWithoutGeneratedCodeAttribute(_matrix.Value);

		// Assert
		Assert.Empty(missing);
		Assert.Matches("""GeneratedCodeAttribute\("GoldBull\.CodeTools", "[0-9]+(\.[0-9]+){1,3}"\)""", _matrix.Value.AllGeneratedSource);
	}

	/// <summary>
	/// Every generated method and nested type is marked as not user code for the debugger, so F11 steps over it and Just My Code
	/// hides it.
	/// </summary>
	[Fact]
	public void Matrix_EveryGeneratedMethodAndType_IsMarkedDebuggerNonUserCode()
	{
		// Arrange & Act
		IReadOnlyList<string> missing = GeneratedSyntax.MethodsAndTypesWithoutAttribute(_matrix.Value, "DebuggerNonUserCodeAttribute");

		// Assert
		Assert.Empty(missing);
		Assert.Contains("[global::System.Diagnostics.DebuggerNonUserCodeAttribute]", _matrix.Value.AllGeneratedSource, StringComparison.Ordinal);
	}

	/// <summary>
	/// Every generated method and nested type is excluded from code coverage, so the generated branches do not count against the
	/// percentages of the project that declares the log methods.
	/// </summary>
	[Fact]
	public void Matrix_EveryGeneratedMethodAndType_IsExcludedFromCodeCoverage()
	{
		// Arrange & Act
		IReadOnlyList<string> missing = GeneratedSyntax.MethodsAndTypesWithoutAttribute(_matrix.Value, "ExcludeFromCodeCoverageAttribute");

		// Assert
		Assert.Empty(missing);
		Assert.Contains("[global::System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute]", _matrix.Value.AllGeneratedSource, StringComparison.Ordinal);
	}

	/// <summary>
	/// The two attributes are valid on types and methods only; none of them is written on a field, which would not compile.
	/// </summary>
	[Fact]
	public void Matrix_NoFieldCarriesTheDebuggerOrCoverageAttributes()
	{
		// Arrange & Act
		IReadOnlyList<string> debugger = GeneratedSyntax.FieldsWithAttribute(_matrix.Value, "DebuggerNonUserCodeAttribute");
		IReadOnlyList<string> coverage = GeneratedSyntax.FieldsWithAttribute(_matrix.Value, "ExcludeFromCodeCoverageAttribute");

		// Assert
		Assert.Empty(debugger);
		Assert.Empty(coverage);
		Assert.NotEmpty(GeneratedSyntax.FieldsWithAttribute(_matrix.Value, "GeneratedCodeAttribute"));
	}

	/// <summary>
	/// The inspection for an attribute on methods and types does find a method that lacks it, and ignores a field.
	/// </summary>
	[Fact]
	public void MethodsAndTypesWithoutAttribute_FindsAMethodThatLacksIt()
	{
		// Arrange
		GeneratorRun baseline = GeneratorHarness.Run(LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello.")]
			public static partial void Hello(ILogger logger);
			"""));
		GeneratorRun faked = WithGeneratedTree(baseline, """
			partial class Fake
			{
				private static readonly int _field = 1;

				[global::System.Diagnostics.DebuggerNonUserCodeAttribute]
				void Marked() { }

				void Bare() { }
			}
			""");

		// Act
		IReadOnlyList<string> missing = GeneratedSyntax.MethodsAndTypesWithoutAttribute(faked, "DebuggerNonUserCodeAttribute");

		// Assert
		Assert.Empty(GeneratedSyntax.MethodsAndTypesWithoutAttribute(baseline, "DebuggerNonUserCodeAttribute"));
		Assert.Contains("Bare", Assert.Single(missing), StringComparison.Ordinal);
	}

	/// <summary>
	/// Every namespace and every type the generated code names is written with <c>global::</c> in front.
	/// </summary>
	[Fact]
	public void Matrix_EveryTypeReference_IsGlobalQualified()
	{
		// Arrange & Act
		IReadOnlyList<string> unqualified = GeneratedSyntax.UnqualifiedReferences(_matrix.Value);

		// Assert
		Assert.Empty(unqualified);
	}

	/// <summary>
	/// Types of the user's own that happen to be named like the framework namespaces do not capture the generated references.
	/// </summary>
	[Fact]
	public void Generate_UserTypesNamedLikeNamespaces_DoNotCaptureTheGeneratedReferences()
	{
		// Arrange
		string source = LogSource.Wrap("""
			namespace Company
			{
				public class System
				{
				}

				public class Microsoft
				{
				}

				public class GoldBull
				{
				}

				public static partial class Log
				{
					[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
					public static partial void Hello(ILogger logger, string name);
				}
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Empty(GeneratedSyntax.UnqualifiedReferences(run));
	}

	/// <summary>
	/// The receiver of an extension method keeps <c>this</c>.
	/// </summary>
	[Fact]
	public void Matrix_ExtensionMethod_KeepsThisOnTheReceiver()
	{
		// Arrange & Act
		string generated = _matrix.Value.GeneratedSources["Matrix.ExtensionLog.LocalizedLog.g.cs"];

		// Assert
		Assert.Contains("public static partial void Greeting(this global::Microsoft.Extensions.Logging.ILogger logger, string name)", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// The state of a message is a private readonly struct inside the declaring type, so it cannot be seen from outside.
	/// </summary>
	[Fact]
	public void Matrix_StateTypes_ArePrivateReadonlyStructs()
	{
		// Arrange & Act
		string generated = _matrix.Value.GeneratedSources["Matrix.StaticLog.LocalizedLog.g.cs"];

		// Assert
		Assert.Contains("private readonly struct __GreetedLocalizedLogState : global::System.Collections.Generic.IReadOnlyList<", generated, StringComparison.Ordinal);
		Assert.Equal(GeneratedText.Count(generated, "private readonly struct "), GeneratedText.Count(generated, "LocalizedLogState : global::System.Collections.Generic.IReadOnlyList<"));
	}

	#endregion

	#region Resource files are read at build time

	/// <summary>
	/// The texts of resource files are baked into the code, so nothing generated reads a resource at run time.
	/// </summary>
	[Fact]
	public void Matrix_NeverUsesAResourceManager()
	{
		// Arrange & Act
		string all = _matrix.Value.AllGeneratedSource;

		// Assert
		AssertNoRuntimeResourceAccess(all);
	}

	/// <summary>
	/// Methods whose text and translations come from resource files get constants, not resource lookups.
	/// </summary>
	[Fact]
	public void Generate_TextsFromResourceFiles_AreConstantsInTheCode()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information)]
			public static partial void Hello(ILogger logger, string name);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.RunFiles(
			[("/src/Log.cs", source)],
			[
				("/src/Texts.resx", ResxText.Create(("Log.Hello", "Hello {Name}."))),
				("/src/Texts.de.resx", ResxText.Create(("Log.Hello", "Hallo {Name}."))),
			]);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		AssertNoRuntimeResourceAccess(generated);
		Assert.Contains("handler.AppendLiteral(\"Hallo \");", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendLiteral(\"Hello \");", generated, StringComparison.Ordinal);
	}

	#endregion

	#region The inspections themselves

	/// <summary>
	/// The inspection for unqualified references does find them: a namespace written without <c>global::</c>, and a type
	/// named through a <c>using</c>, are both reported, and a qualified reference is not.
	/// </summary>
	[Fact]
	public void UnqualifiedReferences_FindsNamespacesAndTypesNotQualifiedWithGlobal()
	{
		// Arrange
		GeneratorRun baseline = GeneratorHarness.Run(LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello.")]
			public static partial void Hello(ILogger logger);
			"""));
		GeneratorRun withNamespace = WithGeneratedTree(baseline, "partial class FakeOne { private System.Uri _uri; }");
		GeneratorRun withUsing = WithGeneratedTree(baseline, "using System;\npartial class FakeTwo { private Uri _uri; }");
		GeneratorRun qualified = WithGeneratedTree(baseline, "partial class FakeThree { private global::System.Uri _uri; }");

		// Act
		IReadOnlyList<string> namespaceFindings = GeneratedSyntax.UnqualifiedReferences(withNamespace);
		IReadOnlyList<string> usingFindings = GeneratedSyntax.UnqualifiedReferences(withUsing);
		IReadOnlyList<string> qualifiedFindings = GeneratedSyntax.UnqualifiedReferences(qualified);

		// Assert
		Assert.Empty(GeneratedSyntax.UnqualifiedReferences(baseline));
		Assert.Contains("System", Assert.Single(namespaceFindings), StringComparison.Ordinal);
		Assert.Contains(usingFindings, finding => finding.StartsWith("Uri in ", StringComparison.Ordinal) || finding.Contains(": Uri in ", StringComparison.Ordinal));
		Assert.Empty(qualifiedFindings);
	}

	/// <summary>
	/// The inspection for the generated-code attribute does find a member that lacks it.
	/// </summary>
	[Fact]
	public void MembersWithoutGeneratedCodeAttribute_FindsAMemberThatLacksIt()
	{
		// Arrange
		GeneratorRun baseline = GeneratorHarness.Run(LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello.")]
			public static partial void Hello(ILogger logger);
			"""));
		GeneratorRun faked = WithGeneratedTree(baseline, """
			partial class Fake
			{
				void Bare() { }

				[global::System.CodeDom.Compiler.GeneratedCodeAttribute("x", "1")]
				void Marked() { }
			}
			""");

		// Act
		IReadOnlyList<string> missing = GeneratedSyntax.MembersWithoutGeneratedCodeAttribute(faked);

		// Assert
		Assert.Empty(GeneratedSyntax.MembersWithoutGeneratedCodeAttribute(baseline));
		Assert.Contains("Bare", Assert.Single(missing), StringComparison.Ordinal);
	}

	#endregion

	#region Declaration modifiers

	/// <summary>
	/// The modifiers of the method, in the order they were written, are copied to the generated declaration.
	/// </summary>
	[Theory]
	[InlineData("public static")]
	[InlineData("internal static")]
	[InlineData("private static")]
	[InlineData("protected static")]
	[InlineData("protected internal static")]
	[InlineData("private protected static")]
	[InlineData("static public")]
	[InlineData("static")]
	public void Generate_StaticMethodModifiers_AreCopied(string modifiers)
	{
		// Arrange
		string source = LogSource.Wrap($$"""
			public partial class Holder
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				{{modifiers}} partial void Hello(ILogger logger, string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("\n" + new string(' ', 4) + modifiers + " partial void Hello(", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// The modifiers of an instance method are copied to the generated declaration.
	/// </summary>
	[Theory]
	[InlineData("public")]
	[InlineData("internal")]
	[InlineData("private")]
	[InlineData("protected")]
	[InlineData("protected internal")]
	[InlineData("private protected")]
	[InlineData("public virtual")]
	[InlineData("internal virtual")]
	public void Generate_InstanceMethodModifiers_AreCopied(string modifiers)
	{
		// Arrange
		string source = LogSource.ServiceClass($$"""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
			{{modifiers}} partial void Hello(string name);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("\n" + new string(' ', 4) + modifiers + " partial void Hello(", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// A <c>readonly</c> method of a struct stays readonly.
	/// </summary>
	[Fact]
	public void Generate_ReadonlyStructMethod_KeepsReadonly()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public partial struct Holder
			{
				public ILogger? Logger;

				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public readonly partial void Hello(string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("public readonly partial void Hello(string name)", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	#endregion

	private static void AssertNoRuntimeResourceAccess(string generated)
	{
		Assert.DoesNotContain("ResourceManager", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("System.Resources", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("GetString(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(".resx", generated, StringComparison.Ordinal);
	}

	private static GeneratorRun WithGeneratedTree(GeneratorRun run, string source)
		=> run with { OutputCompilation = run.OutputCompilation.AddSyntaxTrees(GeneratorHarness.ParseTree("/fake/Fake.LocalizedLog.g.cs", source)) };

	[GeneratedRegex(@"__\w+Struct\b")]
	private static partial Regex StructNameRegex();
}
