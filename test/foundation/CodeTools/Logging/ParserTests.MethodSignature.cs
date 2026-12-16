// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

public sealed partial class ParserTests
{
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
}
