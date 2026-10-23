// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of what a session knows about the prompt: the cut of a prompt line, the base prompt, and the mode rules.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PromptStateTests
{
	private static PlatformDescriptor Descriptor(PromptSpec prompt) => new()
	{
		Name = "sample",
		Terminal = new TerminalSpec(),
		Prompt = prompt,
	};

	private static PromptState StateFor(PromptSpec prompt) => new(Descriptor(prompt), new PatternCache());

	// The prompt of SR Linux, which the platform of the Nokia package describes: the registry that holds the driver supplies it.
	private static PromptSpec NokiaPrompt()
	{
		Assert.True(AllDrivers.Registry.TryGetPlatform("nokia_srl", out PlatformDescriptor? platform), "The driver registry holds no platform for nokia_srl.");
		return platform.Prompt;
	}

	/// <summary>
	/// Verifies that the prompt is cut at the first terminator that ends the line or is followed by white space.
	/// </summary>
	[Theory]
	[InlineData("router#", "router#")]
	[InlineData("  router#  ", "router#")]
	[InlineData("router# show clock", "router#")]
	[InlineData("a#b# ", "a#b#")]
	[InlineData("user@host:~$ ls -la", "user@host:~$")]
	[InlineData("no terminator here", "no terminator here")]
	[InlineData("", "")]
	public void Cut_AtTheFirstTerminatorFollowedByWhiteSpace(string line, string expected)
	{
		// Arrange
		string[] terminators = ["#", ">", "$"];

		// Act
		string prompt = PromptState.Cut(line, terminators);

		// Assert
		Assert.Equal(expected, prompt);
	}

	/// <summary>
	/// Verifies that a multi-character terminator is found and that an empty terminator never matches.
	/// </summary>
	[Fact]
	public void Cut_WithAMultiCharacterTerminator_FindsIt()
	{
		// Arrange
		string[] terminators = ["", "]]"];

		// Act
		string prompt = PromptState.Cut("host[[x]] typed", terminators);

		// Assert
		Assert.Equal("host[[x]]", prompt);
	}

	/// <summary>
	/// Verifies that the prompt pattern is built from the terminators when the descriptor sets none, and taken from the descriptor when it does.
	/// </summary>
	[Fact]
	public void PatternOf_BuildsFromTheTerminatorsOrTakesThePattern()
	{
		// Arrange
		PromptSpec derived = new() { Terminators = ["#", "$"] };
		PromptSpec explicitPattern = new() { Pattern = @"\w+>\z" };

		// Act
		string built = PromptState.PatternOf(derived);

		// Assert
		Assert.Matches(built, "router# ");
		Assert.Matches(built, "user@host:~$");
		Assert.DoesNotMatch(built, "router# show");
		Assert.Equal(@"\w+>\z", PromptState.PatternOf(explicitPattern));
	}

	/// <summary>
	/// Verifies that a new state knows nothing yet.
	/// </summary>
	[Fact]
	public void New_KnowsNothing()
	{
		// Arrange
		// Act
		PromptState state = StateFor(new PromptSpec());

		// Assert
		Assert.Equal(string.Empty, state.Current);
		Assert.Equal(string.Empty, state.Base);
		Assert.Equal(PlatformMode.Unknown, state.Mode);
	}

	/// <summary>
	/// Verifies that observing a prompt changes the current prompt and the mode, never the base prompt.
	/// </summary>
	[Fact]
	public void Observe_ChangesTheCurrentPromptAndTheMode_NotTheBase()
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec
		{
			Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = @"\(config[^)]*\)#" }],
		});
		state.Rebase("router#");

		// Act
		state.Observe("router(config)#");

		// Assert
		Assert.Equal("router(config)#", state.Current);
		Assert.Equal("router", state.Base);
		Assert.Equal(PlatformMode.Config, state.Mode);
	}

	/// <summary>
	/// Verifies that only the last line of a multi-line prompt text is the prompt, and the mode rules see all of it.
	/// </summary>
	[Fact]
	public void Observe_WithSeveralLines_UsesTheLastLineAsThePrompt()
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec());

		// Act
		state.Observe("banner text\r\nswitch>");

		// Assert
		Assert.Equal("switch>", state.Current);
	}

	/// <summary>
	/// Verifies that a device which prints its prompt several times on one line gives the one prompt, and that the block keeps what was printed.
	/// </summary>
	[Fact]
	public void Observe_WithThePromptPrintedThreeTimesOnOneLine_KeepsOnePromptAsTheCurrentOne()
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec());

		// Act
		state.Observe("\n\n\nrouter# router# router# ");

		// Assert
		Assert.Equal("router#", state.Current);
		Assert.Equal("router# router# router#", state.Block);
	}

	/// <summary>
	/// Verifies that what a user typed after the prompt is not part of the current prompt.
	/// </summary>
	/// <param name="text">The text a read ended with.</param>
	/// <param name="expected">The expected current prompt.</param>
	[Theory]
	[InlineData("host> show clock", "host>")]
	[InlineData("router(config)# interface eth0", "router(config)#")]
	[InlineData("  router#   show run | include #  ", "router#")]
	public void Observe_WithTextTypedAfterThePrompt_CutsTheCurrentPromptAtItsEnd(string text, string expected)
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec());

		// Act
		state.Observe(text);

		// Assert
		Assert.Equal(expected, state.Current);
	}

	/// <summary>
	/// Verifies that a line in which no terminator qualifies stays as the trimmed line: a terminator that is followed by other text does not end a prompt.
	/// </summary>
	/// <param name="text">The text a read ended with.</param>
	/// <param name="expected">The expected current prompt.</param>
	[Theory]
	[InlineData("switch", "switch")]
	[InlineData("  switch  ", "switch")]
	[InlineData("a#b", "a#b")]
	[InlineData("", "")]
	public void Observe_WithALineWithoutATerminator_KeepsTheTrimmedLine(string text, string expected)
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec());

		// Act
		state.Observe(text);

		// Assert
		Assert.Equal(expected, state.Current);
	}

	/// <summary>
	/// Verifies that a line begins with the prompt only when the name, a mode part and a terminator open it, and that a prompt which is only a terminator counts only as a line of its own.
	/// </summary>
	/// <param name="prompt">The prompt the base prompt is derived from.</param>
	/// <param name="line">The line.</param>
	/// <param name="begins">Whether the line begins with the prompt.</param>
	[Theory]
	[InlineData("router#", "router#", true)]
	[InlineData("router#", "router# show x", true)]
	[InlineData("router#", "router(config-if)#", true)]
	[InlineData("router#", "\rrouter> x", true)]
	[InlineData("router#", "see router# here", false)]
	[InlineData("router#", " router#", false)]
	[InlineData("router#", "router uptime is 1 week", false)]
	[InlineData("#", "#", true)]
	[InlineData("#", "# a comment", false)]
	public void PromptStart_MatchesOnlyALineThatBeginsWithTheWholePrompt(string prompt, string line, bool begins)
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec { Terminators = [">", "#"] });

		// Act
		state.Rebase(prompt);
		bool matched = state.PromptStart()!.IsMatch(line);

		// Assert
		Assert.Equal(begins, matched);
	}

	/// <summary>
	/// Verifies that there is no expression for the prompt while there is no base prompt.
	/// </summary>
	[Fact]
	public void PromptStart_WithoutABasePrompt_IsNull()
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec { Terminators = ["#"] });

		// Act
		state.Observe("router#");

		// Assert
		Assert.Null(state.PromptStart());
	}

	/// <summary>
	/// Verifies that the cut follows the terminators of the platform and that the first listed terminator that qualifies decides.
	/// </summary>
	[Fact]
	public void Observe_UsesTheTerminatorsOfThePlatform()
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec { Terminators = ["$", "#"] });

		// Act
		state.Observe("user@host:~$ echo # done");

		// Assert
		Assert.Equal("user@host:~$", state.Current);
	}

	/// <summary>
	/// Verifies that a text of several lines whose last line repeats the prompt keeps every line in the block, has the single prompt as the current one, and decides the mode from the block.
	/// </summary>
	[Fact]
	public void Observe_WithSeveralLinesEndingInARepeatedPrompt_KeepsTheBlockAndDecidesTheModeFromIt()
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec
		{
			Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = @"\{ candidate \}" }],
		});

		// Act
		state.Observe("\r\n--{ candidate }--\r\nA:n1# A:n1# A:n1# \r\n   ");

		// Assert
		Assert.Equal("--{ candidate }--\r\nA:n1# A:n1# A:n1#", state.Block);
		Assert.Equal("A:n1#", state.Current);
		Assert.Equal(PlatformMode.Config, state.Mode);
	}

	/// <summary>
	/// Verifies that a prompt no mode rule matches is the user mode, and that the first matching rule wins.
	/// </summary>
	[Fact]
	public void Observe_MapsThePromptToTheFirstMatchingModeRule()
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec
		{
			Modes =
			[
				new ModeRule { Mode = PlatformMode.Enable, Pattern = @"#\z" },
				new ModeRule { Mode = PlatformMode.Config, Pattern = @"\(config\)#\z" },
			],
		});

		// Act
		state.Observe("router(config)#");
		PlatformMode first = state.Mode;
		state.Observe("router>");

		// Assert
		Assert.Equal(PlatformMode.Enable, first);
		Assert.Equal(PlatformMode.User, state.Mode);
	}

	/// <summary>
	/// Verifies that rebasing strips the terminator, keeps a bare terminator as it is, and shortens the base where the platform asks for it.
	/// </summary>
	[Theory]
	[InlineData("router#", null, "router")]
	[InlineData("#", null, "#")]
	[InlineData("a-very-long-router-name#", 10, "a-very-lon")]
	[InlineData("short>", 10, "short")]
	public void Rebase_StripsTheTerminatorAndShortens(string prompt, int? maximum, string expected)
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec { BasePromptMaxLength = maximum });

		// Act
		state.Rebase(prompt);

		// Assert
		Assert.Equal(expected, state.Base);
		Assert.Equal(prompt, state.Current);
	}

	/// <summary>
	/// Verifies that a prompt without a terminator cannot be a base prompt, that the failure says how long the refused text was, and that it does not quote the device text.
	/// </summary>
	[Fact]
	public void Rebase_WithoutATerminator_ThrowsWithoutQuotingThePrompt()
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec());

		// Act
		DevicePromptNotFoundException error = Assert.Throws<DevicePromptNotFoundException>(() => state.Rebase("secret-text-without-terminator"));

		// Assert
		Assert.Equal(NetTillerFailureKind.PromptNotFound, error.FailureKind);
		Assert.DoesNotContain("secret-text", error.Message, StringComparison.Ordinal);
		Assert.Matches(@"(?<!\d)30(?!\d)", error.Message);
	}

	/// <summary>
	/// Verifies that a prompt which is refused leaves the base prompt that was set before it as it was.
	/// </summary>
	[Fact]
	public void Rebase_WithoutATerminator_KeepsTheBasePromptThatWasSet()
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec());
		state.Rebase("router#");

		// Act
		_ = Assert.Throws<DevicePromptNotFoundException>(() => state.Rebase("rout"));

		// Assert
		Assert.Equal("router", state.Base);
	}

	/// <summary>
	/// Verifies that an empty prompt text cannot be a base prompt.
	/// </summary>
	[Fact]
	public void Rebase_WithAnEmptyText_Throws()
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec());

		// Act
		DevicePromptNotFoundException error = Assert.Throws<DevicePromptNotFoundException>(() => state.Rebase("   "));

		// Assert
		Assert.Equal(NetTillerFailureKind.PromptNotFound, error.FailureKind);
		Assert.False(string.IsNullOrWhiteSpace(error.Message));
	}

	/// <summary>
	/// Verifies that a prompt of two lines is found as a block: the match starts at the context line above the prompt line.
	/// </summary>
	[Fact]
	public void MultiLineStart_WithAContextLineAboveThePromptLine_ReturnsTheStartOfTheContextLine()
	{
		// Arrange
		PromptState state = StateFor(NokiaPrompt());
		const string OUTPUT = "show version\nHostname : n1\n\n";
		string text = OUTPUT + "--{ running }--[  ]--\nA:admin@n1# ";

		// Act
		int start = state.MultiLineStart(text);

		// Assert
		Assert.Equal(OUTPUT.Length, start);
	}

	/// <summary>
	/// Verifies that a prompt of one line is not a block, and neither is a pattern that matches the end of a line of output.
	/// </summary>
	/// <param name="text">The text a read ended with.</param>
	[Theory]
	[InlineData("show version\nrouter# ")]
	[InlineData("some output $ ")]
	[InlineData("router# ")]
	public void MultiLineStart_WithAPromptOfOneLine_ReturnsMinusOne(string text)
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec { Terminators = ["#", "$"], Pattern = @"[\$#][ \t]*\z" });

		// Act
		int start = state.MultiLineStart(text);

		// Assert
		Assert.Equal(-1, start);
	}

	/// <summary>
	/// Verifies that a context line that is not directly above a prompt line is no block: output that merely looks like the context line is kept.
	/// </summary>
	[Fact]
	public void MultiLineStart_WhenTheTextDoesNotEndWithThePrompt_ReturnsMinusOne()
	{
		// Arrange
		PromptState state = StateFor(NokiaPrompt());
		const string TEXT = "--{ running }--[  ]--\nA:admin@n1# show version\nHostname : n1\n";

		// Act
		int start = state.MultiLineStart(TEXT);

		// Assert
		Assert.Equal(-1, start);
	}

	/// <summary>
	/// Verifies that a context line that follows other text on its own line is no block: the block starts at the start of a line, so output that ends with something that looks like a prompt is kept.
	/// </summary>
	[Fact]
	public void MultiLineStart_WhenTheContextLineFollowsTextOnItsLine_ReturnsMinusOne()
	{
		// Arrange
		PromptState state = StateFor(NokiaPrompt());
		const string TEXT = "show version\nHostname : n1 --{ running }--[  ]--\nA:admin@n1# ";

		// Act
		int start = state.MultiLineStart(TEXT);

		// Assert
		Assert.Equal(-1, start);
	}

	/// <summary>
	/// Verifies that only the end of a large text is searched: the block is found after a megabyte of output, and a text that holds a context line far above the end is not mistaken for one.
	/// </summary>
	[Fact]
	public void MultiLineStart_AfterALargeOutput_FindsTheBlockAtTheEndOnly()
	{
		// Arrange
		PromptState state = StateFor(NokiaPrompt());
		string output = string.Concat(Enumerable.Repeat("0123456789012345678901234567890123456789012345678901234567890123456789\n", 16384));
		string text = output + "\n--{ + running }--[  ]--\nA:admin@n1#";

		// Act
		int start = state.MultiLineStart(text);

		// Assert
		Assert.Equal(output.Length + 1, start);
	}
}
