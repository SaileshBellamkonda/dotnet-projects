// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves the Plivo answer URL carries the spoken message as one escaped <c>text</c> query parameter, whether or not
/// the configured URL already has a query string.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class AnswerUrlTests
{
	[Theory]
	[InlineData("https://example.com/answer", "hello world", "https://example.com/answer?text=hello%20world")]
	[InlineData("https://example.com/answer?lang=en", "a&b c", "https://example.com/answer?lang=en&text=a%26b%20c")]
	[InlineData("https://example.com/answer?", "hello", "https://example.com/answer?text=hello")]
	[InlineData("https://example.com:8443/answer?lang=en#top", "x=1&y=2", "https://example.com:8443/answer?lang=en&text=x%3D1%26y%3D2#top")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void BuildAnswerUrl_AddsTheEscapedMessageToTheExistingQuery(string configured, string message, string expected)
	{
		string actual = OpsRotaPlusPhoneCallNotificationService.BuildAnswerUrl(configured, message);

		Assert.Equal(expected, actual);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void BuildAnswerUrl_WithARelativeUrl_ThrowsUriFormatException()
	{
		Assert.Throws<UriFormatException>(() => OpsRotaPlusPhoneCallNotificationService.BuildAnswerUrl("answer/path", "hello"));
	}
}
