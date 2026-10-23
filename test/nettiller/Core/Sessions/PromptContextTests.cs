// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the cleaning of an output when a platform prints a context line above its prompt (<see cref="PromptSpec.ContextLinePattern"/>) or repeats the prompt line in the output
/// (<see cref="PromptSpec.StripsEveryPromptLine"/>).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PromptContextTests
{
	private const string CONTEXT_LINE = @"^[ \t]*\[edit[^\]\r\n]*\][ \t\r]*$";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestSessions.Token;

	private static PlatformDescriptor WithContext(PlatformDescriptor descriptor) =>
		descriptor with { Prompt = descriptor.Prompt with { ContextLinePattern = CONTEXT_LINE } };

	private static PlatformDescriptor WithEveryPromptLine(PlatformDescriptor descriptor) =>
		descriptor with { Prompt = descriptor.Prompt with { StripsEveryPromptLine = true } };

	private Task<DeviceSession> OpenAsync(PlatformDescriptor descriptor, ModalDevice device) =>
		DescriptorDriver.OpenAsync(descriptor, device.Transport, _time);

	/// <summary>
	/// Verifies that the context line above the prompt goes with the prompt line.
	/// </summary>
	[Fact]
	public async Task StripPrompt_WithAContextLineAboveThePrompt_TakesBothOff()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync(WithContext(VendorDescriptors.CiscoIos()), new ModalDevice(_time));

		// Act
		string stripped = session.StripPrompt("a\nb\n[edit interfaces]\nrouter>");

		// Assert
		Assert.Equal("a\nb", stripped);
	}

	/// <summary>
	/// Verifies that a lone context line goes too, even when no prompt line follows it.
	/// </summary>
	[Fact]
	public async Task StripPrompt_WithOnlyAContextLine_ReturnsEmpty()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync(WithContext(VendorDescriptors.CiscoIos()), new ModalDevice(_time));

		// Act
		string stripped = session.StripPrompt("[edit]");

		// Assert
		Assert.Equal(string.Empty, stripped);
	}

	/// <summary>
	/// Verifies that a line that looks like a context line but is not the last one stays: it is output.
	/// </summary>
	[Fact]
	public async Task StripPrompt_WhenTheContextLineIsNotLast_KeepsIt()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync(WithContext(VendorDescriptors.CiscoIos()), new ModalDevice(_time));

		// Act
		string stripped = session.StripPrompt("[edit]\na\nrouter>");

		// Assert
		Assert.Equal("[edit]\na", stripped);
	}

	/// <summary>
	/// Verifies that a platform without a context line pattern keeps the line.
	/// </summary>
	[Fact]
	public async Task StripPrompt_WithoutAContextLinePattern_KeepsTheLine()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync(VendorDescriptors.CiscoIos(), new ModalDevice(_time));

		// Act
		string stripped = session.StripPrompt("a\n[edit]\nrouter>");

		// Assert
		Assert.Equal("a\n[edit]", stripped);
	}

	/// <summary>
	/// Verifies that a platform that repeats its prompt line in the output has every line that begins with the prompt taken off, and not only the last one.
	/// </summary>
	[Fact]
	public async Task StripPrompt_WithEveryPromptLine_TakesEveryLineThatBeginsWithThePromptOff()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync(WithEveryPromptLine(VendorDescriptors.CiscoIos()), new ModalDevice(_time));

		// Act
		string stripped = session.StripPrompt("a\nrouter> show x\nc\nrouter>");

		// Assert
		Assert.Equal("a\nc", stripped);
	}

	/// <summary>
	/// Verifies that a session that has no base prompt yet keeps its lines, instead of taking every line off because every line holds the empty string (the prompt line, which is last and empty, goes as
	/// it does on any platform).
	/// </summary>
	[Fact]
	public async Task StripPrompt_WithEveryPromptLineAndNoBasePrompt_KeepsTheText()
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add("no_base_prompt", static () => new NoBasePromptDriver()).Build();
		await using DeviceSession session = await TestSessions.OpenAsync(new ModalDevice(_time).Transport, TestSessions.Options("no_base_prompt", _time, driverRegistry: registry));

		// Act
		string stripped = session.StripPrompt("a\nb\n");

		// Assert
		Assert.Equal(string.Empty, session.BasePrompt);
		Assert.Equal("a\nb", stripped);
	}

	/// <summary>
	/// Verifies that the output of a command loses the context line above the prompt, as the cleaning of a text does.
	/// </summary>
	/// <summary>
	/// Verifies that a platform that takes every prompt line off removes no line inside the output while it has no base prompt, and nothing at all behind the prompt of another device.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The text without its prompt.</param>
	/// <returns>A task that completes when the text was asserted.</returns>
	[Theory]
	[InlineData("a\nrouter# x\nrouter#", "a\nrouter# x")]
	[InlineData("a\nrouter# x\nswitch#", "a\nrouter# x\nswitch#")]
	public async Task StripPrompt_WithEveryPromptLineAndNoBasePrompt_RemovesTheTrailingPromptOnly(string text, string expected)
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add("no_base_prompt", static () => new NoBasePromptDriver()).Build();
		await using DeviceSession session = await TestSessions.OpenAsync(new ModalDevice(_time).Transport, TestSessions.Options("no_base_prompt", _time, driverRegistry: registry));

		// Act
		string stripped = session.StripPrompt(text);

		// Assert
		Assert.Equal(expected, stripped);
	}

	[Fact]
	public async Task SendCommandAsync_WithAContextLineAboveThePrompt_ReturnsTheOutputWithoutIt()
	{
		// Arrange
		ModalDevice device = new ModalDevice(_time).Show("show clock", "10:00:00", "[edit]");
		await using DeviceSession session = await OpenAsync(WithContext(VendorDescriptors.CiscoIos()), device);

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", null, Token);

		// Assert
		Assert.Equal("10:00:00", result.Output);
	}

	/// <summary>
	/// Verifies that a context line that is part of the prompt block is cut with the block and the context pattern does not cut a second line: an output that itself ends with a line the pattern describes keeps it.
	/// </summary>
	[Fact]
	public async Task StripPrompt_WhenThePromptIsABlockOfTwoLines_CutsOnlyTheBlock()
	{
		// Arrange
		JunosScript device = new();
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", device.Attach(_time), _time);

		// Act
		string stripped = session.StripPrompt("a\n[edit]\n[edit]\nnetops@junos1#");

		// Assert
		Assert.Equal("a\n[edit]", stripped);
	}

	/// <summary>
	/// Verifies that PAN-OS cuts its prompt block and keeps a line inside the output that begins with the prompt: with scripting mode on the device prints each prompt once.
	/// </summary>
	[Fact]
	public async Task StripPrompt_WhenAPanosOutputHoldsALineThatBeginsWithThePrompt_KeepsIt()
	{
		// Arrange
		PanosScript device = new();
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", device.Attach(_time), _time);

		// Act
		string stripped = session.StripPrompt("a\nadmin@PA-VM# set x\nc\n[edit]\nadmin@PA-VM#");

		// Assert
		Assert.Equal("a\nadmin@PA-VM# set x\nc", stripped);
	}

	// A driver that reads the first prompt and never looks for the base prompt.
	private sealed class NoBasePromptDriver() : DeviceDriver(WithEveryPromptLine(VendorDescriptors.CiscoIos()))
	{
		protected internal override async ValueTask PrepareAsync(DriverContext context, CancellationToken cancellationToken) =>
			_ = await context.ReadUntilAsync(DriverRead.ToPrompt(), cancellationToken);
	}
}
