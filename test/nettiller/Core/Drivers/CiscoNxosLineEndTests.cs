// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of how the NX-OS driver turns the line ends of the device into line feeds: the table of sequences, and the behaviour when a sequence arrives in more than one piece.
/// </summary>
/// <remarks>
/// The test of a sequence that arrives in more than one piece, which reads nothing of the internals of the core, is in the test project of the Cisco package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoNxosLineEndTests
{
	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies how the driver turns line ends into line feeds: a lone carriage return or line feed first, then the runs of a line feed with carriage returns around it from the shortest to the longest, then
	/// carriage returns that no line feed claims, runs that follow one another, and text with no line end at all.
	/// </summary>
	/// <param name="text">The text the device sends.</param>
	/// <param name="expected">The text after the replacement.</param>
	[Theory]
	[InlineData("\r", "\n")]
	[InlineData("a\rb", "a\nb")]
	[InlineData("a\nb", "a\nb")]
	[InlineData("\r\n", "\n")]
	[InlineData("a\r\nb", "a\nb")]
	[InlineData("a\r\r\nb", "a\nb")]
	[InlineData("a\r\r\n\rb", "a\nb")]
	[InlineData("a\n\rb", "a\n\nb")]
	[InlineData("a\r\r\rb", "a\n\n\nb")]
	[InlineData("a\r\r\n\rb\r\r\n\rc", "a\nb\nc")]
	[InlineData("a\r\r\n\r\r\n\rb", "a\n\nb")]
	[InlineData("a\r\n\rb", "a\nb")]
	[InlineData("a\r\r\n\r\nb", "a\n\nb")]
	[InlineData("a\r\r\n\r\r\r\n\rb", "a\n\nb")]
	[InlineData("plain", "plain")]
	[InlineData("", "")]
	public async Task ReplaceLineEnds_WithLineEndSequences_ReturnsSingleLineFeeds(string text, string expected)
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);

		// Act
		string normalized = session.ReplaceLineEnds(text);

		// Assert
		Assert.Equal(expected, normalized);
	}
}
