// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the line ends of the <c>cisco_asa</c> platform: the expression that names them, as data, and what the session returns for a reply that holds each of them.
/// </summary>
/// <remarks>
/// <para>
/// The firewall ends a line with a carriage return and a line feed, and some output adds up to two more carriage returns in front of the line feed, or one behind it. Three carriage returns in front of the line feed is the longest run that is one line end; the
/// carriage return before such a run is a line end of its own. No vendor document describes the carriage returns beyond the pair, so the rows record the rule of the product. The line-feed normalization of the session is tested in the test project of the core; these tests
/// read the expression of the platform description.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoAsaLineEndTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies the longest line end that the expression takes at each position: one to three carriage returns in front of the line feed, a carriage return behind it, a line feed with a carriage return behind it, and nothing for a lone line feed or a lone carriage
	/// return. A run of four carriage returns is taken from its second carriage return, so the first one is left over.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expectedIndex">The index at which the first line end starts, or -1 when the text holds none.</param>
	/// <param name="expectedLength">The length of the first line end, or zero when the text holds none.</param>
	[Theory]
	[InlineData("a\r\nb", 1, 2)]
	[InlineData("a\r\r\nb", 1, 3)]
	[InlineData("a\r\r\r\nb", 1, 4)]
	[InlineData("a\r\r\r\r\nb", 2, 4)]
	[InlineData("a\r\n\rb", 1, 3)]
	[InlineData("a\r\r\n\rb", 1, 4)]
	[InlineData("a\r\r\r\n\rb", 1, 5)]
	[InlineData("a\r\r\r\r\n\rb", 2, 5)]
	[InlineData("a\n\rb", 1, 2)]
	[InlineData("a\n\r\rb", 1, 2)]
	[InlineData("a\nb", -1, 0)]
	[InlineData("a\rb", -1, 0)]
	[InlineData("a\r\rb", -1, 0)]
	[InlineData("ab", -1, 0)]
	public void LinefeedPattern_TakesTheLongestLineEndAtAPosition(string text, int expectedIndex, int expectedLength)
	{
		// Arrange
		string? pattern = CiscoAsaPlatform.Descriptor.Terminal.LinefeedPattern;

		// Act
		Match match = Regex.Match(text, pattern!, RegexOptions.None, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expectedIndex, match.Success ? match.Index : -1);
		Assert.Equal(expectedLength, match.Success ? match.Length : 0);
	}

	/// <summary>
	/// Verifies what the session returns for a reply that holds each line end: every combination of the platform is one line feed, a carriage return that belongs to none is one line feed too, and a run of four carriage returns in front of the line feed is two line ends, the
	/// first carriage return and the three that join the line feed.
	/// </summary>
	/// <param name="reply">The text the firewall prints between the echo of the command and the prompt.</param>
	/// <param name="expected">The output the session returns.</param>
	[Theory]
	[InlineData("l1\r\nl2", "l1\nl2")]
	[InlineData("l1\r\r\nl2", "l1\nl2")]
	[InlineData("l1\r\r\r\nl2", "l1\nl2")]
	[InlineData("l1\r\r\r\r\nl2", "l1\n\nl2")]
	[InlineData("l1\r\n\rl2", "l1\nl2")]
	[InlineData("l1\r\r\r\n\rl2", "l1\nl2")]
	[InlineData("l1\n\rl2", "l1\nl2")]
	[InlineData("l1\rl2", "l1\nl2")]
	[InlineData("l1\nl2", "l1\nl2")]
	public async Task SendCommandAsync_WhenTheReplyHoldsALineEnd_ReturnsOneLineFeedForIt(string reply, string expected)
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		transport.On("show test\n", "show test\r\n" + reply + "\r\nciscoasa#");

		// Act
		CommandResult result = await session.SendCommandAsync("show test", null, Ct);

		// Assert
		Assert.Equal(expected, result.Output);
	}
}
