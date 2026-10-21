// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="RedactorProvider"/> (WebhookUrl) never writes any part of a webhook URL to logs: a webhook URL normally ends in its secret token.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WebhookUrlRedactionTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Redact_WithAUrl_ErasesTheWholeUrl()
	{
		string? masked = RedactorProvider.Default.Redact(Taxonomy.WebhookUrl, "https://example.com/webhook/T000/B000/XXXX");
		Assert.Equal(string.Empty, masked);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Redact_WithAShortUrl_ErasesIt()
	{
		string? masked = RedactorProvider.Default.Redact(Taxonomy.WebhookUrl, "http");
		Assert.Equal(string.Empty, masked);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Redact_WithNull_ReturnsNull()
	{
		Assert.Null(RedactorProvider.Default.Redact(Taxonomy.WebhookUrl, null));
	}
}
