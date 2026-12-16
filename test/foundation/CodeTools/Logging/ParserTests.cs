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
public sealed partial class ParserTests
{
	private const string LOGGER = "global::Microsoft.Extensions.Logging.ILogger";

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
