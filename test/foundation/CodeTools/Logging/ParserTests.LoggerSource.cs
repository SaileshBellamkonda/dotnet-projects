// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

public sealed partial class ParserTests
{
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
}
