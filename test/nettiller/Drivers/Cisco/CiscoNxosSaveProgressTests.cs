// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the NX-OS save while its progress bar arrives in pieces, and of the prompts that the description still has to read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoNxosSaveProgressTests
{
	private const string SAVE = "copy running-config startup-config";

	private static readonly ConfigOptions _saveOnly = new() { SaveAfter = true, EnterConfigMode = false, ExitConfigMode = false };

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a save does not end where an arrival stops inside the bar, drawn once or drawn again after a carriage return.
	/// </summary>
	[Theory]
	[InlineData("[", "#", "###", "####    ", "####] 100%\r\n")]
	[InlineData("[#", "\r[##", "    ]  40%\r[###", "#", "] 100%\r\n")]
	[InlineData("Saving [#", "#", " #", "#", "] 100%\r\n")]
	public async Task Save_ProgressBarInPieces_WaitsForTheEndOfTheCopy(string first, string second, string third, string fourth, string fifth)
	{
		// Arrange
		CiscoCliStub device = Device([first, second, third, fourth, fifth, "Copy complete.\r\nrouter#"]);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", device.Transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync([], _saveOnly, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Contains("Copy complete.", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an error printed after the bar fails the save.
	/// </summary>
	[Fact]
	public async Task Save_ErrorAfterTheProgressBar_Fails()
	{
		// Arrange
		CiscoCliStub device = Device(["[#", "###", "####] 100%\r\n", "%Error opening nvram:/startup-config (Permission denied)\r\nrouter#"]);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", device.Transport, _time);

		// Act and assert
		await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([], _saveOnly, Ct));
	}

	/// <summary>
	/// Verifies which ends of a text the NX-OS prompt pattern takes for a prompt.
	/// </summary>
	[Theory]
	[InlineData("switch#", true)]
	[InlineData("switch# ", true)]
	[InlineData("switch>", true)]
	[InlineData("sw-01.lab_a(config)#", true)]
	[InlineData("switch(config-if-range)# ", true)]
	[InlineData("\u001b[Kswitch#", true)]
	[InlineData("[########] 100%\nswitch#", true)]
	[InlineData("#", true)]
	[InlineData("[", false)]
	[InlineData("[#", false)]
	[InlineData("[####    ", false)]
	[InlineData("[    ]   0%#", false)]
	[InlineData("switch# copy running-config startup-config\n[##", false)]
	[InlineData("\u001b[K[##", false)]
	public void Prompt_Pattern_LeavesTheProgressBarOut(string text, bool prompt)
	{
		// Arrange
		PromptSpec spec = CiscoNxosPlatform.Descriptor.Prompt;
		Assert.NotNull(spec.Pattern);

		// Act
		bool matched = Regex.IsMatch(text, spec.Pattern, spec.PatternOptions, TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal(prompt, matched);
	}

	private CiscoCliStub Device(IReadOnlyList<string> pieces)
	{
		CiscoCliStub device = new(_time);
		device.Transport.On(SAVE + "\n", [new ScriptChunk(SAVE + "\r\n"), .. pieces.Select(static (piece, index) => new ScriptChunk(piece, TimeSpan.FromSeconds(index + 1)))]);
		return device;
	}
}
