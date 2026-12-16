// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests of the generator's handling of parameters classified with a <c>Microsoft.Extensions.Compliance</c> attribute: where
/// the redactor provider comes from, what is generated, which shapes are refused, and that the feature is off when the
/// compliance assembly is not referenced.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ClassificationTests
{
	private const string PROVIDER = "global::Microsoft.Extensions.Compliance.Redaction.IRedactorProvider";

	#region Where the redactor provider comes from

	/// <summary>
	/// A static method takes the redactor provider from its <c>IRedactorProvider</c> parameter.
	/// </summary>
	[Fact]
	public void Generate_ProviderParameter_IsUsedToRedact()
	{
		// Arrange
		string source = Source("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public static partial void Hello(ILogger logger, [Secret] string value, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = GeneratedOf(run);
		Assert.Contains("redactors == null ? string.Empty : redactors.GetRedactor(__LocalizedLogClassification0).Redact(value, null, __formatCulture)", generated, StringComparison.Ordinal);
		Assert.Contains("Hello(global::Microsoft.Extensions.Logging.ILogger logger, string value, " + PROVIDER + "? redactors)", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// An instance method takes the redactor provider from the only <c>IRedactorProvider</c> field of its type.
	/// </summary>
	[Fact]
	public void Generate_ProviderField_IsUsedToRedact()
	{
		// Arrange
		string source = Source("""
			public sealed partial class Service
			{
				private readonly ILogger _logger;
				private readonly IRedactorProvider _redactors;

				public Service(ILogger logger, IRedactorProvider redactors)
				{
					_logger = logger;
					_redactors = redactors;
				}

				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public partial void Hello([Secret] string value);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("this._redactors == null ? string.Empty : this._redactors.GetRedactor(__LocalizedLogClassification0)", GeneratedOf(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// An instance method takes the redactor provider from the primary-constructor parameter of its type.
	/// </summary>
	[Fact]
	public void Generate_ProviderPrimaryConstructorParameter_IsUsedToRedact()
	{
		// Arrange
		string source = Source("""
			public sealed partial class Service(ILogger logger, IRedactorProvider redactors)
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public partial void Hello([Secret] string value);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = GeneratedOf(run);
		Assert.Contains("redactors == null ? string.Empty : redactors.GetRedactor(__LocalizedLogClassification0)", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("this.redactors", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A provider parameter wins over a provider field.
	/// </summary>
	[Fact]
	public void Generate_ProviderParameterAndField_PrefersTheParameter()
	{
		// Arrange
		string source = Source("""
			public sealed partial class Service
			{
				private readonly ILogger _logger;
				private readonly IRedactorProvider _redactors;

				public Service(ILogger logger, IRedactorProvider redactors)
				{
					_logger = logger;
					_redactors = redactors;
				}

				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public partial void Hello([Secret] string value, IRedactorProvider other);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = GeneratedOf(run);
		Assert.Contains("other.GetRedactor(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("this._redactors", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A class that implements the provider interface can be passed in place of the interface.
	/// </summary>
	[Fact]
	public void Generate_ConcreteProviderType_IsAccepted()
	{
		// Arrange
		string source = Source("""
			public sealed class OwnProvider : IRedactorProvider
			{
				public Redactor GetRedactor(DataClassificationSet classifications) => NullRedactor.Instance;
			}

			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public static partial void Hello(ILogger logger, [Secret] string value, OwnProvider redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("redactors.GetRedactor(__LocalizedLogClassification0)", GeneratedOf(run), StringComparison.Ordinal);
	}

	#endregion

	#region Refused shapes

	/// <summary>
	/// A classified parameter without any redactor provider in reach is an error and the method is not generated.
	/// </summary>
	[Theory]
	[InlineData("static")]
	[InlineData("primary")]
	public void Generate_ClassifiedParameterWithoutAProvider_ReportsGBLOG030(string kind)
	{
		// Arrange
		string source = kind == "static"
			? Source("""
				public static partial class Log
				{
					[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
					public static partial void Hello(ILogger logger, [Secret] string value);
				}
				""")
			: Source("""
				public sealed partial class Service(ILogger logger)
				{
					[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
					public partial void Hello([Secret] string value);
				}
				""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Equal(["GBLOG030"], run.GeneratorDiagnosticIds);
		Assert.Empty(run.GeneratedSources);
	}

	/// <summary>
	/// Two providers in reach make the choice ambiguous.
	/// </summary>
	[Fact]
	public void Generate_TwoProviderFields_ReportsGBLOG031()
	{
		// Arrange
		string source = Source("""
			public sealed partial class Service
			{
				private readonly ILogger _logger;
				private readonly IRedactorProvider _first;
				private readonly IRedactorProvider _second;

				public Service(ILogger logger, IRedactorProvider first, IRedactorProvider second)
				{
					_logger = logger;
					_first = first;
					_second = second;
				}

				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public partial void Hello([Secret] string value);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Equal(["GBLOG031"], run.GeneratorDiagnosticIds);
		Assert.Empty(run.GeneratedSources);
	}

	/// <summary>
	/// Parameters that play another role cannot carry a classification; the message names the role.
	/// </summary>
	[Theory]
	[InlineData("[Secret] ILogger logger, string value", "logger")]
	[InlineData("ILogger logger, [Secret] Exception ex, string value", "exception")]
	[InlineData("ILogger logger, [Secret] CultureInfo culture, string value", "culture")]
	[InlineData("ILogger logger, [Secret] IEnumerable<int> items, string value", "collection")]
	[InlineData("ILogger logger, [Secret] int[] items, string value", "collection")]
	public void Generate_ClassifiedSpecialParameter_ReportsGBLOG032(string parameters, string role)
	{
		// Arrange
		string source = Source($$"""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Value {Value}.")]
				public static partial void Hello({{parameters}}, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Diagnostic diagnostic = Assert.Single(run.GeneratorDiagnostics, candidate => candidate.Id == "GBLOG032");
		Assert.Contains(" " + role + " parameter", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
		Assert.Empty(run.GeneratedSources);
	}

	/// <summary>
	/// A classified level or provider parameter is refused too.
	/// </summary>
	[Theory]
	[InlineData("ILogger logger, [Secret] LogLevel level, string value, IRedactorProvider? redactors", "log level")]
	[InlineData("ILogger logger, string value, [Secret] IRedactorProvider? redactors", "redactor provider")]
	public void Generate_ClassifiedLevelOrProvider_ReportsGBLOG032(string parameters, string role)
	{
		// Arrange
		string source = Source($$"""
			public static partial class Log
			{
				[LocalizedLoggerMessage("Value {Value}.")]
				public static partial void Hello({{parameters}});
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Diagnostic diagnostic = Assert.Single(run.GeneratorDiagnostics, candidate => candidate.Id == "GBLOG032");
		Assert.Contains(" " + role + " parameter", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
	}

	/// <summary>
	/// Attributes the generator cannot replay are refused: named arguments, type and array arguments, and a second
	/// classification on the same parameter.
	/// </summary>
	[Theory]
	[InlineData("[Named(Extra = 1)]", "named arguments")]
	[InlineData("[Typed(typeof(string))]", "not a simple constant")]
	[InlineData("[Array(new[] { 1, 2 })]", "not a simple constant")]
	[InlineData("[Secret, Labelled(\"x\", Sensitivity.Low)]", "more than one")]
	public void Generate_UnsupportedClassificationAttribute_ReportsGBLOG033(string attribute, string reason)
	{
		// Arrange
		string source = Source($$"""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public static partial void Hello(ILogger logger, {{attribute}} string value, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Diagnostic diagnostic = Assert.Single(run.GeneratorDiagnostics, candidate => candidate.Id == "GBLOG033");
		Assert.Contains(reason, diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
		Assert.Empty(run.GeneratedSources);
	}

	/// <summary>
	/// A classification that is applied through an attribute that merely has the same name is not a classification.
	/// </summary>
	[Fact]
	public void Generate_LookalikeAttribute_IsNotAClassification()
	{
		// Arrange
		string source = Source("""
			[AttributeUsage(AttributeTargets.Parameter)]
			public sealed class SensitiveAttribute : Attribute
			{
			}

			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Value {Value}.")]
				public static partial void Hello(ILogger logger, [Sensitive] string value);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.DoesNotContain("GetRedactor", GeneratedOf(run), StringComparison.Ordinal);
	}

	#endregion

	#region The feature is off without the compliance assembly

	/// <summary>
	/// When the compilation does not reference the compliance abstractions, nothing is classified and a parameter with an
	/// attribute of any other kind compiles and is logged as it is.
	/// </summary>
	[Fact]
	public void Generate_WithoutTheComplianceAssembly_DoesNotRedact()
	{
		// Arrange
		string source = """
			using System;
			using GoldBull.Logging;
			using Microsoft.Extensions.Logging;

			[AttributeUsage(AttributeTargets.Parameter)]
			public sealed class SecretAttribute : Attribute
			{
			}

			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public static partial void Hello(ILogger logger, [Secret] string value);
			}
			""";

		// Act
		GeneratorRun run = GeneratorHarness.RunFiles(
			[("/src/File0.cs", source)],
			[],
			includeReference: name => !name.Equals("Microsoft.Extensions.Compliance.Abstractions.dll", StringComparison.OrdinalIgnoreCase));

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.DoesNotContain("GetRedactor", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("Classification", generated, StringComparison.Ordinal);
		Assert.Contains("private readonly string _value;", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendFormatted(_value);", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Without the compliance abstractions the sanity check is real: the same source with the assembly present redacts.
	/// </summary>
	[Fact]
	public void Generate_WithTheComplianceAssembly_RedactsTheSameShape()
	{
		// Arrange
		string source = Source("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public static partial void Hello(ILogger logger, [Secret] string value, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.RunFiles([("/src/File0.cs", source)], [], includeReference: _ => true);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("GetRedactor", GeneratedOf(run), StringComparison.Ordinal);
	}

	#endregion

	private static string Source(string body) => LogSource.WithClassification(body);

	private static string GeneratedOf(GeneratorRun run) => RunAssert.OnlySource(run);
}
