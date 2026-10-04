// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests of <see cref="LogMethodParser"/> through the whole generator: every shape of logging method it accepts must compile
/// without a warning and produce the code that shape calls for.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserTests
{
	private const string LOGGER = "global::Microsoft.Extensions.Logging.ILogger";

	#region Where the logger comes from

	/// <summary>
	/// A static method takes the logger from its <c>ILogger</c> parameter.
	/// </summary>
	[Fact]
	public void Generate_StaticMethodWithALoggerParameter_UsesTheParameter()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
			public static partial void Hello(ILogger logger, string name);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("public static partial void Hello(" + LOGGER + " logger, string name)", generated, StringComparison.Ordinal);
		Assert.Contains("if (logger != null && logger.IsEnabled(global::Microsoft.Extensions.Logging.LogLevel.Information))", generated, StringComparison.Ordinal);
		Assert.Contains("logger.Log(", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// An extension method keeps <c>this</c> on its first parameter and takes the logger from it.
	/// </summary>
	[Fact]
	public void Generate_ExtensionMethod_KeepsThisOnTheReceiver()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public static partial class LoggerExtensions
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public static partial void Hello(this ILogger logger, string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("public static partial void Hello(this " + LOGGER + " logger, string name)", generated, StringComparison.Ordinal);
		Assert.Contains("logger != null && logger.IsEnabled(", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// An instance method takes the logger from the only <c>ILogger</c> field of its type.
	/// </summary>
	[Fact]
	public void Generate_InstanceMethodWithALoggerField_UsesTheField()
	{
		// Arrange
		string source = LogSource.ServiceClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
			public partial void Hello(string name);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("public partial void Hello(string name)", generated, StringComparison.Ordinal);
		Assert.Contains("if (this._logger != null && this._logger.IsEnabled(", generated, StringComparison.Ordinal);
		Assert.Contains("this._logger.Log(", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A template argument whose type shows its type name when rendered is warned about, and only that kind: the types that format
	/// themselves (primitives, <c>IFormattable</c>, enums, collections, records, tuples, anything that overrides <c>ToString</c>) and
	/// the ones whose runtime type is unknown (interfaces, <c>object</c>) are not.
	/// </summary>
	[Theory]
	[InlineData("Plain", true)]
	[InlineData("PlainStruct", true)]
	[InlineData("PlainStruct?", true)]
	[InlineData("Action", true)]
	[InlineData("System.Threading.CancellationToken", true)]
	[InlineData("System.Threading.Tasks.Task", true)]
	[InlineData("DerivedFromPlain", true)]
	[InlineData("string", false)]
	[InlineData("int", false)]
	[InlineData("int?", false)]
	[InlineData("DateTime", false)]
	[InlineData("Guid", false)]
	[InlineData("TimeSpan", false)]
	[InlineData("Color", false)]
	[InlineData("Color?", false)]
	[InlineData("int[]", false)]
	[InlineData("List<int>", false)]
	[InlineData("object", false)]
	[InlineData("IDisposable", false)]
	[InlineData("Exception", false)]
	[InlineData("Rec", false)]
	[InlineData("RecStruct", false)]
	[InlineData("(int, string)", false)]
	[InlineData("KeyValuePair<string, int>", false)]
	[InlineData("System.Text.StringBuilder", false)]
	[InlineData("Uri", false)]
	[InlineData("Named", false)]
	[InlineData("DerivedFromNamed", false)]
	public void Generate_ArgumentType_IsWarnedAboutOnlyWhenItRendersAsItsTypeName(string type, bool warned)
	{
		// Arrange
		string source = LogSource.Wrap($$"""
			public class Plain { }
			public struct PlainStruct { }
			public class DerivedFromPlain : Plain { }
			public class Named { public override string ToString() => "named"; }
			public class DerivedFromNamed : Named { }
			public record Rec(int A);
			public record struct RecStruct(int A);
			public enum Color { Red }

			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Value}.")]
				public static partial void Hello(ILogger logger, {{type}} value);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Equal(warned, run.GeneratorDiagnosticIds.Contains("GBLOG039"));
	}

	/// <summary>
	/// An argument the message does not name is reported as unused, not also for its type, and a classified argument is redacted
	/// before it is rendered, so its type does not matter either.
	/// </summary>
	[Fact]
	public void Generate_ArgumentTheMessageDoesNotRender_IsNotWarnedAboutItsType()
	{
		// Arrange
		string source = LogSource.WithClassification("""
			public class Plain { }

			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Value}.")]
				public static partial void Unused(ILogger logger, int value, Plain extra);

				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Value}.")]
				public static partial void Classified(ILogger logger, [Secret] Plain value, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.DoesNotContain("GBLOG039", run.GeneratorDiagnosticIds);
		Assert.Contains("GBLOG014", run.GeneratorDiagnosticIds);
	}

	/// <summary>
	/// A <c>ref</c> parameter keeps its modifier in the written method and reaches the state as a plain value.
	/// </summary>
	[Fact]
	public void Generate_RefParameter_IsDeclaredAsRefAndStoredByValue()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Count {Count}.")]
			public static partial void Hello(ILogger logger, ref int count);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("public static partial void Hello(global::Microsoft.Extensions.Logging.ILogger logger, ref int count)", generated, StringComparison.Ordinal);
		Assert.Contains("public __HelloLocalizedLogState(global::System.IFormatProvider __formatProvider, int count)", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// An instance method takes the logger from the <c>ILogger</c> parameter of the primary constructor.
	/// </summary>
	[Fact]
	public void Generate_InstanceMethodWithAPrimaryConstructorLogger_UsesTheParameter()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public sealed partial class Service(ILogger logger)
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public partial void Hello(string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("if (logger != null && logger.IsEnabled(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("this.logger", generated, StringComparison.Ordinal);
		Assert.Contains("logger.Log(", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A field wins over a primary-constructor parameter of the same type, so the two do not make the logger ambiguous.
	/// </summary>
	[Fact]
	public void Generate_FieldAndPrimaryConstructorLogger_PrefersTheField()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public sealed partial class Service(ILogger logger)
			{
				private readonly ILogger _own = logger;

				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public partial void Hello(string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("this._own.Log(", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// A primary constructor parameter that a field of another type hides is not used as the logger, because the name would read the
	/// field in the generated method; the generator says so, next to the error that the method has no logger.
	/// </summary>
	[Fact]
	public void Generate_PrimaryConstructorLoggerHiddenByAFieldOfAnotherType_ReportsItAndDoesNotUseIt()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public sealed partial class Service(ILogger logger)
			{
				private readonly object logger = logger;

				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public partial void Hello(string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Diagnostic hidden = Assert.Single(run.GeneratorDiagnostics, diagnostic => diagnostic.Id == "GBLOG035");
		Assert.Equal(DiagnosticSeverity.Info, hidden.Severity);
		Assert.Contains("'logger'", hidden.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
		Assert.Contains("GBLOG009", run.GeneratorDiagnosticIds);
		Assert.Empty(run.GeneratedSources);
	}

	/// <summary>
	/// A parameter of the logging method with the name of the primary constructor parameter hides it in the same way.
	/// </summary>
	[Fact]
	public void Generate_PrimaryConstructorLoggerHiddenByAMethodParameter_ReportsItAndDoesNotUseIt()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public sealed partial class Service(ILogger logger)
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name} on {Logger}.")]
				public partial void Hello(string name, string logger);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Contains("GBLOG035", run.GeneratorDiagnosticIds);
		Assert.Contains("GBLOG009", run.GeneratorDiagnosticIds);
	}

	/// <summary>
	/// A member of a base class hides the parameter too, unless it is private there, where the derived class cannot see it.
	/// </summary>
	[Theory]
	[InlineData("protected object logger = new object();", true)]
	[InlineData("private object logger = new object();", false)]
	public void Generate_PrimaryConstructorLoggerAndABaseMember_HidesItOnlyWhenTheMemberIsVisible(string member, bool hidden)
	{
		// Arrange
		string source = LogSource.Wrap($$"""
			public class Base
			{
				{{member}}
			}

			public sealed partial class Service(ILogger logger) : Base
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public partial void Hello(string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Equal(hidden, run.GeneratorDiagnosticIds.Contains("GBLOG035"));
		Assert.Equal(!hidden, run.GeneratedSources.Count == 1);
	}

	/// <summary>
	/// A member of the right type with the name of the parameter does not hide it: a record's positional property reads the same logger.
	/// </summary>
	[Fact]
	public void Generate_PrimaryConstructorLoggerWithAPropertyOfTheSameTypeAndName_StillUsesIt()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public sealed partial record Service(ILogger logger)
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public partial void Hello(string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("logger.Log(", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// The redactor provider is looked up the same way, so a hidden primary constructor parameter is not used for it either.
	/// </summary>
	[Fact]
	public void Generate_PrimaryConstructorProviderHiddenByAField_ReportsItAndDoesNotUseIt()
	{
		// Arrange
		string source = LogSource.WithClassification("""
			public sealed partial class Service(ILogger logger, IRedactorProvider redactors)
			{
				private readonly object redactors = redactors;

				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public partial void Hello([Secret] string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Contains("GBLOG035", run.GeneratorDiagnosticIds);
		Assert.Contains("GBLOG030", run.GeneratorDiagnosticIds);
	}

	/// <summary>
	/// A logger parameter wins over a logger field.
	/// </summary>
	[Fact]
	public void Generate_ParameterAndField_PrefersTheParameter()
	{
		// Arrange
		string source = LogSource.ServiceClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
			public partial void Hello(ILogger other, string name);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("other.Log(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("this._logger", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A field of a type derived from <c>ILogger</c>, such as <c>ILogger&lt;T&gt;</c>, counts as a logger.
	/// </summary>
	[Fact]
	public void Generate_GenericLoggerField_IsAccepted()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public sealed partial class Service
			{
				private readonly ILogger<Service> _logger;

				public Service(ILogger<Service> logger)
				{
					_logger = logger;
				}

				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public partial void Hello(string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("this._logger.Log(", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// A protected logger field of a base class is found.
	/// </summary>
	[Fact]
	public void Generate_ProtectedLoggerFieldOfABaseClass_IsUsed()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public abstract class Base
			{
				protected readonly ILogger Logger;

				protected Base(ILogger logger)
				{
					Logger = logger;
				}
			}

			public sealed partial class Derived : Base
			{
				public Derived(ILogger logger) : base(logger)
				{
				}

				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public partial void Hello(string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("this.Logger.Log(", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	#endregion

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

	#region Template arguments

	/// <summary>
	/// A method with any number of template arguments, from none to ten, gets a state that carries all of them.
	/// </summary>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	[InlineData(7)]
	[InlineData(8)]
	[InlineData(9)]
	[InlineData(10)]
	public void Generate_TemplateArguments_AreCarriedByTheState(int count)
	{
		// Arrange
		string parameters = string.Concat(Enumerable.Range(0, count).Select(index => ", int a" + index.ToString(CultureInfo.InvariantCulture)));
		string message = count == 0
			? "No arguments."
			: string.Join(" ", Enumerable.Range(0, count).Select(index => "{A" + index.ToString(CultureInfo.InvariantCulture) + "}"));
		string source = LogSource.StaticClass($$"""
			[LocalizedLoggerMessage(LogLevel.Information, "{{message}}")]
			public static partial void Hello(ILogger logger{{parameters}});
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		string countText = (count + 1).ToString(CultureInfo.InvariantCulture);
		Assert.Contains("public int Count => " + countText + ";", generated, StringComparison.Ordinal);
		Assert.Contains("case " + count.ToString(CultureInfo.InvariantCulture) + ": return new global::System.Collections.Generic.KeyValuePair<string, object?>(\"{OriginalFormat}\"", generated, StringComparison.Ordinal);
		Assert.Equal(count, GeneratedText.Count(generated, "private readonly int _a"));
		Assert.Equal(count, GeneratedText.Count(generated, "handler.AppendFormatted(_a"));
	}

	/// <summary>
	/// A method with no placeholder in its message and no arguments is fine.
	/// </summary>
	[Fact]
	public void Generate_MessageWithoutPlaceholders_IsAppendedAsALiteral()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Just text.")]
			public static partial void Hello(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("handler.AppendLiteral(\"Just text.\");", generated, StringComparison.Ordinal);
		Assert.Contains("new global::System.Runtime.CompilerServices.DefaultInterpolatedStringHandler(10, 0, null)", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// An empty message is allowed, and its arguments are not reported as unused.
	/// </summary>
	[Fact]
	public void Generate_EmptyMessage_AllowsUnusedArguments()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "")]
			public static partial void Hello(ILogger logger, int value);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("new global::System.Collections.Generic.KeyValuePair<string, object?>(\"value\", _value)", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Placeholders match parameters ignoring case, and the structured property keeps the spelling of the template.
	/// </summary>
	[Fact]
	public void Generate_PlaceholderCase_DoesNotHaveToMatchTheParameter()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Order {OrderId}.")]
			public static partial void Hello(ILogger logger, int orderId);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("KeyValuePair<string, object?>(\"OrderId\", _orderId)", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// A placeholder used twice reads its argument twice.
	/// </summary>
	[Fact]
	public void Generate_RepeatedPlaceholder_ReadsTheArgumentTwice()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "{Value} and again {Value}.")]
			public static partial void Hello(ILogger logger, int value);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Equal(2, GeneratedText.Count(generated, "handler.AppendFormatted(_value);"));
		Assert.Contains("(12, 2, __formatProvider)", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Alignment and format of a placeholder are passed on to the handler.
	/// </summary>
	[Fact]
	public void Generate_AlignmentAndFormat_ArePassedToTheHandler()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "[{Amount,10:N2}] [{Name,-6}] [{Date:HH:mm}]")]
			public static partial void Hello(ILogger logger, decimal amount, string name, DateTime date);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("handler.AppendFormatted(_amount, 10, \"N2\");", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendFormatted(_name, -6);", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendFormatted(_date, \"HH:mm\");", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Escaped braces in the message are literal braces in the output, and the original format keeps them escaped.
	/// </summary>
	[Fact]
	public void Generate_EscapedBraces_AreLiteralTextInTheOutput()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Set {{{Name}}} now.")]
			public static partial void Hello(ILogger logger, string name);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("handler.AppendLiteral(\"Set {\");", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendLiteral(\"} now.\");", generated, StringComparison.Ordinal);
		Assert.Contains("OriginalFormat => \"Set {{{Name}}} now.\";", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Quotes, backslashes, line breaks and tabs in the message are escaped in the generated literals.
	/// </summary>
	[Fact]
	public void Generate_MessageWithQuotesAndBackslashes_IsEscapedInTheOutput()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Say \"hi\" \\ done\n{Name}\t.")]
			public static partial void Hello(ILogger logger, string name);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("handler.AppendLiteral(\"Say \\\"hi\\\" \\\\ done\\n\");", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendLiteral(\"\\t.\");", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// The message may be a constant defined elsewhere, since the generator reads the value of the attribute argument.
	/// </summary>
	[Fact]
	public void Generate_MessageFromAConstant_IsUsed()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public static partial class Log
			{
				private const string MESSAGE = "Hello " + "{Name}.";

				[LocalizedLoggerMessage(LogLevel.Information, MESSAGE)]
				public static partial void Hello(ILogger logger, string name);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("handler.AppendLiteral(\"Hello \");", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// A placeholder spelled in two cases is one argument, and its property keeps the first spelling.
	/// </summary>
	[Fact]
	public void Generate_PlaceholderInTwoCases_IsOneArgumentWithTheFirstSpelling()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "{Name} and {name} and {NAME}.")]
			public static partial void Hello(ILogger logger, string name);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("public int Count => 2;", generated, StringComparison.Ordinal);
		Assert.Contains("KeyValuePair<string, object?>(\"Name\", _name)", generated, StringComparison.Ordinal);
		Assert.Equal(3, GeneratedText.Count(generated, "handler.AppendFormatted(_name);"));
	}

	#endregion

	#region Argument types

	/// <summary>
	/// Nullable value types are tested with <c>HasValue</c> and a missing value renders as <c>(null)</c>.
	/// </summary>
	[Theory]
	[InlineData("int?", "int?")]
	[InlineData("Nullable<int>", "int?")]
	[InlineData("DateTime?", "global::System.DateTime?")]
	[InlineData("System.Nullable<System.Guid>", "global::System.Guid?")]
	public void Generate_NullableValueTypeArgument_IsTestedWithHasValue(string declared, string emitted)
	{
		// Arrange
		string source = LogSource.StaticClass($$"""
			[LocalizedLoggerMessage(LogLevel.Information, "Value {Value:G}.")]
			public static partial void Hello(ILogger logger, {{declared}} value);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("Hello(" + LOGGER + " logger, " + emitted + " value)", generated, StringComparison.Ordinal);
		Assert.Contains("private readonly " + emitted + " _value;", generated, StringComparison.Ordinal);
		Assert.Contains("if (_value.HasValue)", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendFormatted(_value.Value, \"G\");", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendFormatted(\"(null)\");", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Reference types are tested against <see langword="null"/>, annotated or not.
	/// </summary>
	[Theory]
	[InlineData("string?", "string?")]
	[InlineData("string", "string")]
	[InlineData("object?", "object?")]
	[InlineData("Uri", "global::System.Uri")]
	public void Generate_ReferenceTypeArgument_IsTestedAgainstNull(string declared, string emitted)
	{
		// Arrange
		string source = LogSource.StaticClass($$"""
			[LocalizedLoggerMessage(LogLevel.Information, "Value {Value}.")]
			public static partial void Hello(ILogger logger, {{declared}} value);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("private readonly " + emitted + " _value;", generated, StringComparison.Ordinal);
		Assert.Contains("if (_value == null)", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendFormatted(\"(null)\");", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Non-nullable value types are appended directly.
	/// </summary>
	[Fact]
	public void Generate_ValueTypeArgument_IsAppendedWithoutANullTest()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Value {Value}.")]
			public static partial void Hello(ILogger logger, int value);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("handler.AppendFormatted(_value);", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("_value == null", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("_value.HasValue", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Collections are rendered through <c>LogValueFormatter.AppendEnumerable</c>; strings are not collections.
	/// </summary>
	[Theory]
	[InlineData("IEnumerable<int>", true)]
	[InlineData("int[]", true)]
	[InlineData("List<string>", true)]
	[InlineData("IReadOnlyDictionary<string, int>", true)]
	[InlineData("IEnumerable<int>?", true)]
	[InlineData("string", false)]
	[InlineData("string?", false)]
	[InlineData("int", false)]
	public void Generate_CollectionArgument_UsesTheEnumerableFormatter(string declared, bool isCollection)
	{
		// Arrange
		string source = LogSource.StaticClass($$"""
			[LocalizedLoggerMessage(LogLevel.Information, "Items {Items}.")]
			public static partial void Hello(ILogger logger, {{declared}} items);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Equal(isCollection, generated.Contains("global::GoldBull.Logging.LogValueFormatter.AppendEnumerable(ref handler, _items);", StringComparison.Ordinal));
	}

	/// <summary>
	/// An <c>in</c> parameter keeps its modifier on the generated method.
	/// </summary>
	[Fact]
	public void Generate_InParameter_KeepsTheModifier()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Value {Value} {Other}.")]
			public static partial void Hello(ILogger logger, in int value, in DateTime other);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("Hello(" + LOGGER + " logger, in int value, in global::System.DateTime other)", generated, StringComparison.Ordinal);
		Assert.Contains("new __HelloLocalizedLogState(__formatCulture, value, other)", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A <c>ref readonly</c> parameter keeps its modifiers on the generated method.
	/// </summary>
	[Fact]
	public void Generate_RefReadonlyParameter_KeepsTheModifiers()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Value {Value}.")]
			public static partial void Hello(ILogger logger, ref readonly int value);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("Hello(" + LOGGER + " logger, ref readonly int value)", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// Parameter names that are C# keywords are written with <c>@</c>, and the property keeps the bare name.
	/// </summary>
	[Fact]
	public void Generate_ReservedWordParameterNames_GetAnAtSign()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Event {event} of class {class} at {int}.")]
			public static partial void Hello(ILogger logger, string @event, string @class, int @int);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("string @event, string @class, int @int)", generated, StringComparison.Ordinal);
		Assert.Contains("_event = @event;", generated, StringComparison.Ordinal);
		Assert.Contains("KeyValuePair<string, object?>(\"class\", _class)", generated, StringComparison.Ordinal);
		Assert.Contains("new __HelloLocalizedLogState(__formatCulture, @event, @class, @int)", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A parameter named like the internal members of the generated state does not clash with them.
	/// </summary>
	[Theory]
	[InlineData("slot")]
	[InlineData("formatProvider")]
	[InlineData("handler")]
	[InlineData("state")]
	[InlineData("index")]
	[InlineData("i")]
	[InlineData("culture")]
	[InlineData("name")]
	[InlineData("dash")]
	public void Generate_ParameterNamedLikeAnInternalMember_StillCompiles(string name)
	{
		// Arrange
		string source = LogSource.StaticClass($$"""
			[LocalizedLoggerMessage(LogLevel.Information, "Value {{{name}}}.")]
			public static partial void Hello(ILogger logger, int {{name}});
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
	}

	#endregion

	#region Exceptions

	/// <summary>
	/// An exception parameter is passed to the logger as the exception, wherever it is declared, and is not a template argument.
	/// </summary>
	[Theory]
	[InlineData("ILogger logger, Exception ex, int value")]
	[InlineData("ILogger logger, int value, Exception ex")]
	[InlineData("Exception ex, ILogger logger, int value")]
	[InlineData("ILogger logger, int value, InvalidOperationException ex")]
	public void Generate_ExceptionParameter_IsPassedAsTheException(string parameters)
	{
		// Arrange
		string source = LogSource.StaticClass($$"""
			[LocalizedLoggerMessage(LogLevel.Error, "Failed {Value}.")]
			public static partial void Hello({{parameters}});
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Equal("ex", GeneratedText.ExceptionArgument(generated));
		Assert.DoesNotContain("_ex", generated, StringComparison.Ordinal);
		Assert.Contains("public int Count => 2;", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Without an exception parameter the logger receives <see langword="null"/>.
	/// </summary>
	[Fact]
	public void Generate_NoExceptionParameter_PassesNull()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Error, "Failed {Value}.")]
			public static partial void Hello(ILogger logger, int value);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Equal("null", GeneratedText.ExceptionArgument(RunAssert.OnlySource(run)));
	}

	/// <summary>
	/// Only the first exception parameter is the exception; a second one is an ordinary argument.
	/// </summary>
	[Fact]
	public void Generate_SecondExceptionParameter_IsAnOrdinaryArgument()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Error, "Failed, caused by {Cause}.")]
			public static partial void Hello(ILogger logger, Exception ex, Exception cause);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Equal("ex", GeneratedText.ExceptionArgument(generated));
		Assert.Contains("private readonly global::System.Exception _cause;", generated, StringComparison.Ordinal);
	}

	#endregion

	#region Level

	/// <summary>
	/// The level of the attribute is written as the matching <c>LogLevel</c> member.
	/// </summary>
	[Theory]
	[InlineData("Trace")]
	[InlineData("Debug")]
	[InlineData("Information")]
	[InlineData("Warning")]
	[InlineData("Error")]
	[InlineData("Critical")]
	[InlineData("None")]
	public void Generate_AttributeLevel_IsWrittenByName(string level)
	{
		// Arrange
		string source = LogSource.StaticClass($$"""
			[LocalizedLoggerMessage(LogLevel.{{level}}, "Hello.")]
			public static partial void Hello(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Equal("global::Microsoft.Extensions.Logging.LogLevel." + level, GeneratedText.LevelArgument(RunAssert.OnlySource(run)));
	}

	/// <summary>
	/// A level that is not one of the named members is written as a cast of its number.
	/// </summary>
	[Fact]
	public void Generate_AttributeLevelOutsideTheNamedRange_IsWrittenAsACast()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage((LogLevel)42, "Hello.")]
			public static partial void Hello(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Equal("(global::Microsoft.Extensions.Logging.LogLevel)42", GeneratedText.LevelArgument(RunAssert.OnlySource(run)));
	}

	/// <summary>
	/// The level may be given as a named argument.
	/// </summary>
	[Fact]
	public void Generate_LevelAsANamedArgument_IsUsed()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(Level = LogLevel.Critical, Message = "Hello.")]
			public static partial void Hello(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Equal("global::Microsoft.Extensions.Logging.LogLevel.Critical", GeneratedText.LevelArgument(RunAssert.OnlySource(run)));
	}

	/// <summary>
	/// Without a level on the attribute, a <c>LogLevel</c> parameter supplies it at run time.
	/// </summary>
	[Fact]
	public void Generate_LevelParameter_SuppliesTheLevelAtRunTime()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage("Dynamic {Value}.")]
			public static partial void Hello(ILogger logger, LogLevel level, int value);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("logger != null && logger.IsEnabled(level)", generated, StringComparison.Ordinal);
		Assert.Equal("level", GeneratedText.LevelArgument(generated));
		Assert.Contains("public int Count => 2;", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// When the attribute has a level, a <c>LogLevel</c> parameter is an ordinary argument and the attribute wins.
	/// </summary>
	[Fact]
	public void Generate_AttributeLevelAndLevelParameter_TreatsTheParameterAsAnArgument()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Warning, "Requested {Level}.")]
			public static partial void Hello(ILogger logger, LogLevel level);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Equal("global::Microsoft.Extensions.Logging.LogLevel.Warning", GeneratedText.LevelArgument(generated));
		Assert.Contains("private readonly global::Microsoft.Extensions.Logging.LogLevel _level;", generated, StringComparison.Ordinal);
	}

	#endregion

	#region Culture

	/// <summary>
	/// A <c>CultureInfo</c> parameter overrides both the format culture and, when translations exist, the message culture.
	/// </summary>
	[Fact]
	public void Generate_CultureParameter_OverridesTheLogCulture()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Price {Price:C}.")]
			public static partial void Hello(ILogger logger, decimal price, CultureInfo culture);
			""");
		(string Path, string Text) german = ("/src/LogMessages.de.resx", ResxText.Create(("Log.Hello", "Preis {Price:C}.")));

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, german);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("__formatCulture = culture ?? global::GoldBull.Logging.LogCulture.FormatCulture;", generated, StringComparison.Ordinal);
		Assert.Contains("__ResolveLocalizedLogSlot(culture ?? global::GoldBull.Logging.LogCulture.MessageCulture)", generated, StringComparison.Ordinal);
		Assert.Contains("new __HelloLocalizedLogState(__slot, __formatCulture, price)", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("_culture", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Without a culture parameter the process-wide log culture is used.
	/// </summary>
	[Fact]
	public void Generate_NoCultureParameter_UsesTheLogCulture()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Price {Price:C}.")]
			public static partial void Hello(ILogger logger, decimal price);
			""");
		(string Path, string Text) german = ("/src/LogMessages.de.resx", ResxText.Create(("Log.Hello", "Preis {Price:C}.")));

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, german);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("__formatCulture = global::GoldBull.Logging.LogCulture.FormatCulture;", generated, StringComparison.Ordinal);
		Assert.Contains("__ResolveLocalizedLogSlot(global::GoldBull.Logging.LogCulture.MessageCulture)", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Without translations there is nothing to select, so no culture resolver is generated and the slot is zero.
	/// </summary>
	[Fact]
	public void Generate_NoTranslations_HasNoCultureResolver()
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
		Assert.DoesNotContain("__ResolveLocalizedLogSlot", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("__LocalizedLogCultures", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("__slot", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A second <c>CultureInfo</c> parameter is an ordinary argument: only the first one overrides the culture.
	/// </summary>
	[Fact]
	public void Generate_SecondCultureParameter_IsAnOrdinaryArgument()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Other culture {Other}.")]
			public static partial void Hello(ILogger logger, CultureInfo culture, CultureInfo other);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("__formatCulture = culture ?? global::GoldBull.Logging.LogCulture.FormatCulture;", generated, StringComparison.Ordinal);
		Assert.Contains("private readonly global::System.Globalization.CultureInfo _other;", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("_culture", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Naming the culture override in the template is an error: the first <c>CultureInfo</c> parameter is not a template
	/// argument. This pins the current behavior, which the descriptor text ("a culture parameter") also states.
	/// </summary>
	[Fact]
	public void Generate_CultureParameterNamedInTheTemplate_IsReported()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Culture {Culture}.")]
			public static partial void Hello(ILogger logger, CultureInfo culture);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Equal(["GBLOG015"], run.GeneratorDiagnosticIds);
		Assert.Empty(run.GeneratedSources);
	}

	#endregion

	#region Enabled check

	/// <summary>
	/// <c>SkipEnabledCheck</c> leaves out the <c>IsEnabled</c> call but still tolerates a <see langword="null"/> logger.
	/// </summary>
	[Fact]
	public void Generate_SkipEnabledCheck_HasNoIsEnabledCall()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Debug, "Hello {Value}.", SkipEnabledCheck = true)]
			public static partial void Hello(ILogger logger, int value);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.DoesNotContain("IsEnabled", generated, StringComparison.Ordinal);
		Assert.Contains("if (logger != null)\n", generated.Replace("                ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
	}

	/// <summary>
	/// By default the generated method asks the logger whether the level is enabled before it builds anything.
	/// </summary>
	[Fact]
	public void Generate_Default_ChecksIsEnabledBeforeBuildingTheState()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Debug, "Hello {Value}.")]
			public static partial void Hello(ILogger logger, int value);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		int check = generated.IndexOf("IsEnabled(global::Microsoft.Extensions.Logging.LogLevel.Debug)", StringComparison.Ordinal);
		int state = generated.IndexOf("new __HelloLocalizedLogState(", StringComparison.Ordinal);
		Assert.True(check >= 0 && check < state);
	}

	#endregion

	#region Overloads and names

	/// <summary>
	/// Overloads of one method name get distinct state types when their resource keys differ.
	/// </summary>
	[Fact]
	public void Generate_OverloadedMethods_GetDistinctStateNames()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Plain.", ResourceKey = "Log.Hello.Plain")]
			public static partial void Hello(ILogger logger);

			[LocalizedLoggerMessage(LogLevel.Information, "With {Value}.", ResourceKey = "Log.Hello.WithValue")]
			public static partial void Hello(ILogger logger, int value);

			[LocalizedLoggerMessage(LogLevel.Information, "With {Text}.", ResourceKey = "Log.Hello.WithText")]
			public static partial void Hello(ILogger logger, string text);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("private readonly struct __HelloLocalizedLogState ", generated, StringComparison.Ordinal);
		Assert.Contains("private readonly struct __Hello1LocalizedLogState ", generated, StringComparison.Ordinal);
		Assert.Contains("private readonly struct __Hello2LocalizedLogState ", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A method whose name looks like a numbered overload does not take over the state name of a real overload.
	/// </summary>
	[Fact]
	public void Generate_OverloadAndAMethodNamedLikeItsSuffix_GetDistinctStateNames()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "A.", ResourceKey = "Log.A")]
			public static partial void Hello(ILogger logger);

			[LocalizedLoggerMessage(LogLevel.Information, "B {Value}.", ResourceKey = "Log.B")]
			public static partial void Hello(ILogger logger, int value);

			[LocalizedLoggerMessage(LogLevel.Information, "C.")]
			public static partial void Hello1(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Equal(3, GeneratedText.Count(generated, "private readonly struct "));
	}

	/// <summary>
	/// Overloads that share a resource key are reported, because a translation could not tell them apart.
	/// </summary>
	[Fact]
	public void Generate_OverloadsWithTheSameResourceKey_AreReported()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Plain.")]
			public static partial void Hello(ILogger logger);

			[LocalizedLoggerMessage(LogLevel.Information, "With {Value}.")]
			public static partial void Hello(ILogger logger, int value);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Contains("GBLOG025", run.GeneratorDiagnosticIds);
	}

	#endregion

	#region Resource keys

	/// <summary>
	/// The default resource key is the chain of type names and the method name, without the namespace; only an entry with
	/// exactly that key is used.
	/// </summary>
	[Fact]
	public void Generate_DefaultResourceKey_IsTheTypeChainAndMethod()
	{
		// Arrange
		string source = LogSource.Wrap("""
			namespace Company.Product
			{
				public static partial class Outer
				{
					public static partial class Inner
					{
						[LocalizedLoggerMessage(LogLevel.Information, "Neutral.")]
						public static partial void Method(ILogger logger);
					}
				}
			}
			""");
		(string Path, string Text) german = ("/src/LogMessages.de.resx", ResxText.Create(
			("Outer.Inner.Method", "RIGHT"),
			("Inner.Method", "WRONG-INNER"),
			("Company.Product.Outer.Inner.Method", "WRONG-NAMESPACE"),
			("Outer.Inner+Method", "WRONG-PLUS"),
			("Method", "WRONG-BARE")));

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, german);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("RIGHT", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("WRONG", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// The type parameters of a generic declaring type are not part of the default resource key.
	/// </summary>
	[Fact]
	public void Generate_DefaultResourceKeyOfAGenericType_LeavesOutTheTypeParameters()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public static partial class Outer<T>
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Neutral {Value}.")]
				public static partial void Method(ILogger logger, T value);
			}
			""");
		(string Path, string Text) german = ("/src/LogMessages.de.resx", ResxText.Create(("Outer.Method", "RIGHT {Value}"), ("Outer<T>.Method", "WRONG {Value}")));

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, german);

		// Assert
		RunAssert.Compiles(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("RIGHT", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("WRONG", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// An explicit resource key replaces the default one.
	/// </summary>
	[Fact]
	public void Generate_ExplicitResourceKey_ReplacesTheDefault()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Neutral.", ResourceKey = "Custom.Key")]
			public static partial void Hello(ILogger logger);
			""");
		(string Path, string Text) german = ("/src/LogMessages.de.resx", ResxText.Create(("Custom.Key", "RIGHT"), ("Log.Hello", "WRONG")));

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, german);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("RIGHT", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("WRONG", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A blank resource key falls back to the default.
	/// </summary>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void Generate_BlankResourceKey_FallsBackToTheDefault(string key)
	{
		// Arrange
		string source = LogSource.StaticClass($$"""
			[LocalizedLoggerMessage(LogLevel.Information, "Neutral.", ResourceKey = "{{key}}")]
			public static partial void Hello(ILogger logger);
			""");
		(string Path, string Text) german = ("/src/LogMessages.de.resx", ResxText.Create(("Log.Hello", "RIGHT")));

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, german);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("RIGHT", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	#endregion

	#region Event ids

	/// <summary>
	/// An event id given as a constructor argument is used as it is.
	/// </summary>
	[Fact]
	public void Generate_EventIdFromTheConstructor_IsUsed()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(42, LogLevel.Information, "Hello.")]
			public static partial void Hello(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Equal(42, GeneratedText.EventId(generated));
		Assert.Equal("nameof(Hello)", GeneratedText.EventName(generated));
	}

	/// <summary>
	/// An event id given as a named argument is used as it is.
	/// </summary>
	[Fact]
	public void Generate_EventIdFromANamedArgument_IsUsed()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(EventId = 43, Level = LogLevel.Information, Message = "Hello.")]
			public static partial void Hello(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Equal(43, GeneratedText.EventId(RunAssert.OnlySource(run)));
	}

	/// <summary>
	/// Zero and negative ids are explicit values too.
	/// </summary>
	[Theory]
	[InlineData(0)]
	[InlineData(-5)]
	[InlineData(int.MaxValue)]
	public void Generate_ExplicitEdgeEventIds_AreUsed(int id)
	{
		// Arrange
		string source = LogSource.StaticClass($$"""
			[LocalizedLoggerMessage({{id}}, LogLevel.Information, "Hello.")]
			public static partial void Hello(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Equal(id, GeneratedText.EventId(RunAssert.OnlySource(run)));
	}

	/// <summary>
	/// Without an explicit id, the id is derived from the method name and is never negative.
	/// </summary>
	[Theory]
	[InlineData("Hello")]
	[InlineData("OrderPlaced")]
	[InlineData("A")]
	[InlineData("PumpFetchFailedBecauseTheUpstreamServiceReturnedAnError")]
	public void Generate_DerivedEventId_IsTheNameHash(string method)
	{
		// Arrange
		string source = LogSource.StaticClass($$"""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello.")]
			public static partial void {{method}}(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		int id = GeneratedText.EventId(RunAssert.OnlySource(run));
		Assert.Equal(LogMethodParser.ComputeEventId(method), id);
		Assert.True(id >= 0);
	}

	/// <summary>
	/// When an event name is given it is hashed in place of the method name, and the name is passed on.
	/// </summary>
	[Fact]
	public void Generate_EventName_IsHashedInPlaceOfTheMethodName()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello.", EventName = "GreetingSent")]
			public static partial void Hello(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Equal(LogMethodParser.ComputeEventId("GreetingSent"), GeneratedText.EventId(generated));
		Assert.NotEqual(LogMethodParser.ComputeEventId("Hello"), GeneratedText.EventId(generated));
		Assert.Equal("\"GreetingSent\"", GeneratedText.EventName(generated));
	}

	/// <summary>
	/// An explicit id wins over the hash of the event name, and the name is still passed on.
	/// </summary>
	[Fact]
	public void Generate_EventIdAndEventName_UseBoth()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(7, LogLevel.Information, "Hello.", EventName = "GreetingSent")]
			public static partial void Hello(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Equal(7, GeneratedText.EventId(generated));
		Assert.Equal("\"GreetingSent\"", GeneratedText.EventName(generated));
	}

	/// <summary>
	/// A blank event name is treated as none.
	/// </summary>
	[Fact]
	public void Generate_BlankEventName_FallsBackToTheMethodName()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello.", EventName = "  ")]
			public static partial void Hello(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Equal(LogMethodParser.ComputeEventId("Hello"), GeneratedText.EventId(generated));
		Assert.Equal("nameof(Hello)", GeneratedText.EventName(generated));
	}

	/// <summary>
	/// The derived id is the same for the same name, and different names give different ids.
	/// </summary>
	[Fact]
	public void ComputeEventId_IsDeterministicAndSpreadsNames()
	{
		// Arrange & Act
		int first = LogMethodParser.ComputeEventId("OrderPlaced");
		int again = LogMethodParser.ComputeEventId("OrderPlaced");
		int other = LogMethodParser.ComputeEventId("OrderCancelled");

		// Assert
		Assert.Equal(first, again);
		Assert.NotEqual(first, other);
	}

	/// <summary>
	/// The id is the 32-bit FNV-1a hash of the name made non-negative, the algorithm the framework's generator uses.
	/// </summary>
	[Theory]
	[InlineData("a", 468965076)]
	[InlineData("", 2128831035)]
	public void ComputeEventId_MatchesTheFnv1aVectors(string text, int expected)
	{
		// Arrange & Act
		int id = LogMethodParser.ComputeEventId(text);

		// Assert
		Assert.Equal(expected, id);
	}

	/// <summary>
	/// The id is never negative, whatever the name.
	/// </summary>
	[Fact]
	public void ComputeEventId_IsNeverNegative()
	{
		// Arrange & Act
		List<int> ids = [.. Enumerable.Range(0, 2000).Select(index => LogMethodParser.ComputeEventId("Method" + index.ToString(CultureInfo.InvariantCulture)))];

		// Assert
		Assert.All(ids, id => Assert.True(id >= 0));
	}

	#endregion

	#region Output order

	/// <summary>
	/// Methods are written in a stable order, by resource key, whatever order they are declared in.
	/// </summary>
	[Fact]
	public void Generate_Methods_AreWrittenSortedByResourceKey()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Z.")]
			public static partial void Zulu(ILogger logger);

			[LocalizedLoggerMessage(LogLevel.Information, "A.")]
			public static partial void Alpha(ILogger logger);

			[LocalizedLoggerMessage(LogLevel.Information, "M.")]
			public static partial void Mike(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		int alpha = generated.IndexOf("public static partial void Alpha(", StringComparison.Ordinal);
		int mike = generated.IndexOf("public static partial void Mike(", StringComparison.Ordinal);
		int zulu = generated.IndexOf("public static partial void Zulu(", StringComparison.Ordinal);
		Assert.True(alpha >= 0 && alpha < mike && mike < zulu);
	}

	#endregion
}
