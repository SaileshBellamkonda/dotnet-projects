// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

public sealed partial class ClassificationTests
{
	#region What is generated

	/// <summary>
	/// The redactor is asked after the enabled check and the raw value is never handed to the state.
	/// </summary>
	[Fact]
	public void Generate_ClassifiedParameter_IsRedactedAfterTheEnabledCheckAndStoredAsText()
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
		int enabled = generated.IndexOf("IsEnabled(", StringComparison.Ordinal);
		int redact = generated.IndexOf("GetRedactor(", StringComparison.Ordinal);
		int create = generated.IndexOf("new __HelloLocalizedLogState(", StringComparison.Ordinal);
		Assert.True(enabled >= 0 && enabled < redact && redact < create, generated);
		Assert.Contains("string? __redacted0 = value == null ? null : (", generated, StringComparison.Ordinal);
		Assert.Contains("new __HelloLocalizedLogState(__formatCulture, __redacted0)", generated, StringComparison.Ordinal);
		Assert.Contains("private readonly string? _value;", generated, StringComparison.Ordinal);
		Assert.Equal(1, GeneratedText.Count(generated, "new __HelloLocalizedLogState("));
	}

	/// <summary>
	/// The classification of a parameter is created once, as a static field of the declaring type.
	/// </summary>
	[Fact]
	public void Generate_ClassifiedParameter_CreatesTheClassificationOnce()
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
		Assert.Contains("private static readonly global::Microsoft.Extensions.Compliance.Classification.DataClassificationSet __LocalizedLogClassification0 = new global::SecretAttribute().Classification;", generated, StringComparison.Ordinal);
		Assert.Equal(1, GeneratedText.Count(generated, "new global::SecretAttribute()"));
	}

	/// <summary>
	/// A missing provider erases the value instead of logging it raw.
	/// </summary>
	[Fact]
	public void Generate_ClassifiedParameter_WithoutAProviderAtRunTime_ErasesTheValue()
	{
		// Arrange
		string source = Source("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public static partial void Hello(ILogger logger, [Secret] int value, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("string? __redacted0 = redactors == null ? string.Empty : redactors.GetRedactor(__LocalizedLogClassification0).Redact(value, null, __formatCulture);", GeneratedOf(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// Two classified parameters are each redacted into their own text, and an unclassified parameter between them is passed on.
	/// </summary>
	[Fact]
	public void Generate_TwoClassifiedParameters_AreRedactedSeparately()
	{
		// Arrange
		string source = Source("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "A {First} B {Plain} C {Second}.")]
				public static partial void Hello(ILogger logger, [Secret] string first, int plain, [Labelled("Hi", Sensitivity.High)] string second, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = GeneratedOf(run);
		Assert.Contains("string? __redacted0 =", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("__redacted1", generated, StringComparison.Ordinal);
		Assert.Contains("string? __redacted2 =", generated, StringComparison.Ordinal);
		Assert.Contains("new __HelloLocalizedLogState(__formatCulture, __redacted0, plain, __redacted2)", generated, StringComparison.Ordinal);
		Assert.Contains("__LocalizedLogClassification1 = new global::SecretAttribute().Classification;", generated, StringComparison.Ordinal);
		Assert.Contains("__LocalizedLogClassification0 = new global::LabelledAttribute(\"Hi\", (global::Sensitivity)5).Classification;", generated, StringComparison.Ordinal);
		Assert.Contains("private readonly string? _first;", generated, StringComparison.Ordinal);
		Assert.Contains("private readonly int _plain;", generated, StringComparison.Ordinal);
		Assert.Contains("private readonly string? _second;", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A classified nullable value type is redacted only when it has a value, and stays missing otherwise.
	/// </summary>
	[Fact]
	public void Generate_ClassifiedNullableValue_IsRedactedOnlyWhenItHasAValue()
	{
		// Arrange
		string source = Source("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Id}.")]
				public static partial void Hello(ILogger logger, [Secret] int? id, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = GeneratedOf(run);
		Assert.Contains("string? __redacted0 = id.HasValue ? (", generated, StringComparison.Ordinal);
		Assert.Contains(".Redact(id.Value, null, __formatCulture)) : null;", generated, StringComparison.Ordinal);
		Assert.Contains("private readonly string? _id;", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A classified value is rendered as text and a missing one as <c>(null)</c>, whatever the original type.
	/// </summary>
	[Theory]
	[InlineData("string")]
	[InlineData("string?")]
	[InlineData("int")]
	[InlineData("int?")]
	[InlineData("Guid")]
	[InlineData("object")]
	public void Generate_ClassifiedParameterOfAnyType_IsStoredAndRenderedAsText(string type)
	{
		// Arrange
		string source = Source($$"""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public static partial void Hello(ILogger logger, [Secret] {{type}} value, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = GeneratedOf(run);
		Assert.Contains("private readonly string? _value;", generated, StringComparison.Ordinal);
		Assert.Contains("if (_value == null)", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendFormatted(\"(null)\");", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendFormatted(_value);", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// The constructor arguments of the classification attribute are replayed as C# constants.
	/// </summary>
	[Fact]
	public void Generate_ClassificationAttributeArguments_AreReplayed()
	{
		// Arrange
		string source = Source("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public static partial void Hello(ILogger logger, [Labelled("say \"hi\"\n", Sensitivity.Low)] string value, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("new global::LabelledAttribute(\"say \\\"hi\\\"\\n\", (global::Sensitivity)1).Classification;", GeneratedOf(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// Primitive constructor arguments of every kind are replayed.
	/// </summary>
	[Fact]
	public void Generate_ClassificationAttributePrimitiveArguments_AreReplayed()
	{
		// Arrange
		string source = Source("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public static partial void Hello(ILogger logger, [Numbers(1, 2L, true, 'x', 1.5, null, 7)] string value, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("new global::NumbersAttribute(1, 2, true, 'x', 1.5, null, 7).Classification;", GeneratedOf(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// Floating-point arguments are replayed with the type the attribute asks for, so a <c>float</c> parameter gets a
	/// <c>float</c> constant and a <c>double</c> keeps all of its digits.
	/// </summary>
	[Fact]
	public void Generate_ClassificationAttributeFloatingPointArguments_AreReplayedWithTheirType()
	{
		// Arrange
		string source = Source("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public static partial void Hello(ILogger logger, [Floating(2.5f, 0.30000000000000004)] string value, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("new global::FloatingAttribute(2.5F, 0.30000000000000004).Classification;", GeneratedOf(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// A classified parameter in an instance method of a struct works too.
	/// </summary>
	[Fact]
	public void Generate_ClassifiedParameterInAStruct_Compiles()
	{
		// Arrange
		string source = Source("""
			public partial struct Holder
			{
				public ILogger? Logger;
				public IRedactorProvider? Redactors;

				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value}.")]
				public partial void Hello([Secret] string value);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("this.Redactors == null ? string.Empty : this.Redactors.GetRedactor(", GeneratedOf(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// A method without a classified parameter needs no provider and generates no redaction.
	/// </summary>
	[Fact]
	public void Generate_NoClassifiedParameter_GeneratesNoRedaction()
	{
		// Arrange
		string source = Source("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Plain {Value}.")]
				public static partial void Hello(ILogger logger, string value);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = GeneratedOf(run);
		Assert.DoesNotContain("GetRedactor", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("Classification", generated, StringComparison.Ordinal);
		Assert.Contains("private readonly string _value;", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A classified placeholder with a format is rendered without it, since the value is already text.
	/// </summary>
	[Fact]
	public void Generate_FormatOnAClassifiedPlaceholder_IsIgnoredWithAWarning()
	{
		// Arrange
		string source = Source("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Secret {Value:N2}.")]
				public static partial void Hello(ILogger logger, [Secret] decimal value, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Equal(["GBLOG034"], run.GeneratorDiagnosticIds);
		RunAssert.Compiles(run);
		string generated = GeneratedOf(run);
		Assert.Contains("handler.AppendFormatted(_value);", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("\"N2\"", generated, StringComparison.Ordinal);
	}

	#endregion
}
