// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests that source which does not compile is left to the compiler: the generator reports nothing on top of the compiler's own errors,
/// whatever is broken, so that nobody gets a second, confusing message while they are still typing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BrokenSourceTests
{
	public static TheoryData<string, string> BrokenMethods => new()
	{
		{ "an error constant for the level", "[LocalizedLoggerMessage(LogLevel.Typo, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, string name);" },
		{ "a string where a level belongs", "[LocalizedLoggerMessage(Level = \"\", Message = \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, string name);" },
		{ "an argument of the wrong type", "[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\", EventName = 5)]\npublic static partial void Hello(ILogger logger, string name);" },
		{ "no constructor that fits", "[LocalizedLoggerMessage(1.5, 2.5)]\npublic static partial void Hello(ILogger logger, string name);" },
		{ "an unresolved parameter type", "[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, MissingType name);" },
		{ "an unresolved return type", "[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial MissingType Hello(ILogger logger, string name);" },
		{ "a parameter without a name", "[LocalizedLoggerMessage(LogLevel.Information, \"Hello.\")]\npublic static partial void Hello(ILogger logger, string);" },
		{ "an attribute on a property", "[LocalizedLoggerMessage(LogLevel.Information, \"Hello.\")]\npublic static int Value { get; }" },
		{ "an attribute on a field", "[LocalizedLoggerMessage(LogLevel.Information, \"Hello.\")]\npublic static int _value;" },
	};

	/// <summary>
	/// The generator says nothing about a method the compiler already rejects, and writes nothing for it.
	/// </summary>
	[Theory]
	[MemberData(nameof(BrokenMethods))]
	public void Run_WithBrokenSource_ReportsNothing(string what, string members)
	{
		// Arrange
		string source = LogSource.StaticClass(members);

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.True(run.GeneratorDiagnostics.IsEmpty, what + ": the generator reported " + string.Join("; ", run.GeneratorDiagnostics.Select(diagnostic => diagnostic.ToString())));
		Assert.Empty(run.GeneratedSources);
	}

	/// <summary>
	/// A good method next to a broken one is still written: the broken one does not take the rest of the type down with it.
	/// </summary>
	[Fact]
	public void Run_WithABrokenMethodNextToAGoodOne_StillWritesTheGoodOne()
	{
		// Arrange
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Typo, "Broken {Name}.")]
			public static partial void Broken(ILogger logger, string name);

			[LocalizedLoggerMessage(LogLevel.Information, "Good {Name}.")]
			public static partial void Good(ILogger logger, string name);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.True(run.GeneratorDiagnostics.IsEmpty);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("void Good(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("void Broken(", generated, StringComparison.Ordinal);
	}
}
