// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

public sealed partial class ParserTests
{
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
}
