// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests of what the emitter leaves out when a method does not need it (the slot, the culture), of the classification fields it shares,
/// and of the summaries it writes for methods that have none.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EmitterShapeTests
{
	#region Slot and culture are written only when they are used

	/// <summary>
	/// A message with a placeholder and no translation formats with the culture but has only one message to choose from, so there is no slot.
	/// </summary>
	[Fact]
	public void Generate_PlaceholderWithoutTranslation_HasACultureButNoSlot()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Price {Price:C}.")]
			public static partial void Hello(ILogger logger, decimal price);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.DoesNotContain("__slot", generated, StringComparison.Ordinal);
		Assert.Contains("__formatCulture", generated, StringComparison.Ordinal);
		Assert.Contains("private readonly global::System.IFormatProvider __formatProvider;", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A message without a placeholder renders the same in every culture: the culture is not read, stored or handed to the handler, and
	/// the state holds nothing but the arguments.
	/// </summary>
	[Fact]
	public void Generate_MessageWithoutPlaceholder_ReadsNoCulture()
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
		Assert.DoesNotContain("__slot", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("__formatCulture", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("__formatProvider", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("LogCulture", generated, StringComparison.Ordinal);
		Assert.Contains("public __HelloLocalizedLogState()", generated, StringComparison.Ordinal);
		Assert.Contains("new __HelloLocalizedLogState()", generated, StringComparison.Ordinal);
		Assert.Contains("DefaultInterpolatedStringHandler(6, 0, null)", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Translations of a message without a placeholder still need the slot to pick the text, but not the culture to format anything.
	/// </summary>
	[Fact]
	public void Generate_TranslatedMessageWithoutPlaceholder_HasASlotButNoCulture()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello.")]
			public static partial void Hello(ILogger logger);
			""");
		(string Path, string Text) german = ("/src/LogMessages.de.resx", ResxText.Create(("Log.Hello", "Hallo.")));

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, german);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("__slot", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("__formatCulture", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("__formatProvider", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A classified value is redacted with the culture even when no placeholder formats it, so the culture stays.
	/// </summary>
	[Fact]
	public void Generate_ClassifiedArgument_KeepsTheCulture()
	{
		// Arrange
		string source = LogSource.WithClassification("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello.")]
				public static partial void Hello(ILogger logger, [Secret] string value, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Contains("__formatCulture", GeneratedOf(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// A message without a placeholder still renders and logs.
	/// </summary>
	[Fact]
	public void Compile_MessageWithoutPlaceholder_StillLogsTheMessage()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello.")]
			public static partial void Hello(ILogger logger);
			""");
		GeneratorRun run = GeneratorHarness.Run(source);

		// Act
		CapturedLog entry = CompiledRun.Invoke(run, "Log", "Hello");

		// Assert
		Assert.Equal("Hello.", entry.Message);
		Assert.Equal("Hello.", entry.OriginalFormat);
	}

	#endregion

	#region Classification fields

	/// <summary>
	/// Parameters that carry the same classification, in one method or in several, share one static field.
	/// </summary>
	[Fact]
	public void Generate_SameClassificationOnSeveralParameters_SharesOneField()
	{
		// Arrange
		string source = LogSource.WithClassification("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {A} {B}.")]
				public static partial void First(ILogger logger, [Secret] string a, [Secret] string b, IRedactorProvider? redactors);

				[LocalizedLoggerMessage(LogLevel.Information, "Hello {C}.")]
				public static partial void Second(ILogger logger, [Secret] string c, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = GeneratedOf(run);
		Assert.Equal(1, Count(generated, "DataClassificationSet __LocalizedLogClassification"));
		Assert.Equal(3, Count(generated, "GetRedactor(__LocalizedLogClassification0)"));
	}

	/// <summary>
	/// Different classifications get different fields, numbered in a fixed order, and the names cannot collide whatever the methods and
	/// the parameters are called: <c>Send_Mail</c> with <c>to</c> and <c>Send</c> with <c>Mail_to</c> used to give the same field name.
	/// </summary>
	[Fact]
	public void Generate_MethodAndParameterNamesThatUsedToCollide_GetDistinctFields()
	{
		// Arrange
		string source = LogSource.WithClassification("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Mail to {To}.")]
				public static partial void Send_Mail(ILogger logger, [Secret] string to, IRedactorProvider? redactors);

				[LocalizedLoggerMessage(LogLevel.Information, "Mail {Mail_to}.")]
				public static partial void Send(ILogger logger, [Labelled("a", Sensitivity.Low)] string mail_to, IRedactorProvider? redactors);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = GeneratedOf(run);
		Assert.Contains("__LocalizedLogClassification0 = new global::LabelledAttribute", generated, StringComparison.Ordinal);
		Assert.Contains("__LocalizedLogClassification1 = new global::SecretAttribute", generated, StringComparison.Ordinal);
	}

	#endregion

	#region Summaries

	/// <summary>
	/// A method without documentation gets a summary that shows what it logs, at which level.
	/// </summary>
	[Fact]
	public void Generate_MethodWithoutDocumentation_GetsASummary()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Warning, "Disk {Disk} is {Percent:P0} full.")]
			public static partial void Hello(ILogger logger, string disk, double percent);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("/// <summary>\n    /// Logs <c>Disk {Disk} is {Percent:P0} full.</c> at Warning level.\n    /// </summary>", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A method with a dynamic level points at the parameter that holds it.
	/// </summary>
	[Fact]
	public void Generate_DynamicLevel_NamesTheLevelParameter()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage("Hello.")]
			public static partial void Hello(ILogger logger, LogLevel @event);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("at the level in <paramref name=\"event\"/>.", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// A message that is empty gets a summary that says so without quoting anything.
	/// </summary>
	[Fact]
	public void Generate_EmptyMessage_GetsASummaryWithoutAQuote()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "")]
			public static partial void Hello(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("/// Logs an entry at Information level.", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// Characters that XML treats specially, and line breaks, are escaped so the comment stays valid and the compiler does not warn about it.
	/// </summary>
	[Fact]
	public void Generate_MessageWithMarkupCharacters_GetsAnEscapedSummary()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Less <b> & more\nsecond line {Value}.")]
			public static partial void Hello(ILogger logger, int value);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("Logs <c>Less &lt;b&gt; &amp; more second line {Value}.</c>", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// A method the author documented keeps that documentation alone: a second summary on the other part of a partial method is a
	/// warning.
	/// </summary>
	[Theory]
	[InlineData("/// <summary>Mine.</summary>")]
	[InlineData("/** <summary>Mine.</summary> */")]
	public void Generate_MethodWithDocumentation_GetsNoSummary(string documentation)
	{
		// Arrange
		string source = LogSource.StaticClass(documentation + "\n[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, string name);");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.DoesNotContain("<summary>", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// Every kind of generated summary is well-formed XML to a compiler that checks documentation comments, whatever the message, the
	/// level and the names are.
	/// </summary>
	[Fact]
	public void Compile_GeneratedSummaries_ArePassedByTheDocumentationChecks()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Warning, "Disk {Disk} is <b>{Percent:P0}</b> & \"full\" ]]> now.\r\nSecond line.")]
			public static partial void Quoted(ILogger logger, string disk, double percent);

			[LocalizedLoggerMessage("Dynamic {Value}.")]
			public static partial void Dynamic(ILogger logger, LogLevel @event, int value);

			[LocalizedLoggerMessage(LogLevel.Information, "")]
			public static partial void Empty(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.RunFiles([("Source.cs", source)], [], documentationMode: DocumentationMode.Diagnose);

		// Assert
		RunAssert.Clean(run);
		Assert.Equal(3, Count(RunAssert.OnlySource(run), "/// <summary>"));
	}

	#endregion

	private static string GeneratedOf(GeneratorRun run) => run.AllGeneratedSource;

	private static int Count(string text, string value)
	{
		int count = 0;

		for (int index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
		{
			count++;
		}

		return count;
	}
}
