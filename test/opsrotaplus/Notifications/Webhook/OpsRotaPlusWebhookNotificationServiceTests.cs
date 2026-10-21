// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="OpsRotaPlusWebhookNotificationService.SendWebhookAsync"/> validates its input before ever
/// reaching the network.
/// </summary>
/// <remarks>
/// Scoped to input validation only - this repo has no live webhook receiver to send against in CI, and a plain
/// <see cref="HttpClient"/> makes no network call at construction.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusWebhookNotificationServiceTests
{
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Test-only HttpClient with no requests ever sent; every case exercised here throws before the service reaches it.")]
	private static OpsRotaPlusWebhookNotificationService CreateService()
	{
		HttpClient httpClient = new();

		return new OpsRotaPlusWebhookNotificationService(httpClient, NullLogger<OpsRotaPlusWebhookNotificationService>.Instance);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Mirrors IOpsRotaPlusWebhookNotificationService.SendWebhookAsync's own webhookUrl parameter, which is deliberately a string.")]
	public async Task SendWebhookAsync_WithAMissingWebhookUrl_ThrowsArgumentException(string? webhookUrl)
	{
		OpsRotaPlusWebhookNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendWebhookAsync(webhookUrl!, "{}", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendWebhookAsync_WithAMissingPayload_ThrowsArgumentException(string? payload)
	{
		OpsRotaPlusWebhookNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendWebhookAsync("https://example.com/webhook", payload!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("not-a-url")]
	[InlineData("/relative/path")]
	[InlineData("ftp:/malformed")]
	[InlineData("ftp://host/path")]
	[InlineData("file:///x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Mirrors IOpsRotaPlusWebhookNotificationService.SendWebhookAsync's own webhookUrl parameter, which is deliberately a string.")]
	public async Task SendWebhookAsync_WithANonAbsoluteWebhookUrl_ThrowsUriFormatException(string webhookUrl)
	{
		OpsRotaPlusWebhookNotificationService service = CreateService();

		await Assert.ThrowsAsync<UriFormatException>(
			() => service.SendWebhookAsync(webhookUrl, "{}", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendWebhookAsync_WithAMalformedWebhookUrl_DoesNotNameTheUrlInTheExceptionMessage()
	{
		// Arrange
		const string URL = "not-a-url-SECRET123";
		OpsRotaPlusWebhookNotificationService service = CreateService();

		// Act
		UriFormatException exception = await Assert.ThrowsAsync<UriFormatException>(
			() => service.SendWebhookAsync(URL, "{}", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.DoesNotContain("SECRET123", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(URL, exception.Message, StringComparison.Ordinal);
		Assert.Contains("not a well-formed absolute HTTP(S) URI", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendWebhookAsync_WhenTheCallFails_LogsNothingOfTheUrlWithTheDefaultRedactors()
	{
		// Arrange
		MessageLogger logger = new();
		using HttpClient httpClient = new();
		OpsRotaPlusWebhookNotificationService service = new(httpClient, logger);

		// Act
		await Assert.ThrowsAsync<UriFormatException>(
			() => service.SendWebhookAsync("not-a-url", "{}", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("Exception : Error sending webhook to ", Assert.Single(logger.Messages));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendWebhookAsync_WhenTheCallFails_LogsTheUrlThroughTheInjectedRedactorProvider()
	{
		// Arrange
		MessageLogger logger = new();
		using HttpClient httpClient = new();
		OpsRotaPlusWebhookNotificationService service = new(httpClient, logger, new FixedRedactorProvider());

		// Act
		await Assert.ThrowsAsync<UriFormatException>(
			() => service.SendWebhookAsync("not-a-url", "{}", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("Exception : Error sending webhook to <redacted>", Assert.Single(logger.Messages));
	}

	/// <summary>
	/// Records every rendered log message.
	/// </summary>
	private sealed class MessageLogger : ILogger<OpsRotaPlusWebhookNotificationService>
	{
		public List<string> Messages { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Messages.Add(formatter(state, exception));
	}

	/// <summary>
	/// Answers every classification with a redactor that writes a fixed marker.
	/// </summary>
	private sealed class FixedRedactorProvider : IRedactorProvider
	{
		public Redactor GetRedactor(DataClassificationSet classifications) => new FixedRedactor();
	}

	/// <summary>
	/// Replaces any value with <c>&lt;redacted&gt;</c>.
	/// </summary>
	private sealed class FixedRedactor : Redactor
	{
		private const string MARKER = "<redacted>";

		public override int GetRedactedLength(ReadOnlySpan<char> input) => MARKER.Length;

		public override int Redact(ReadOnlySpan<char> source, Span<char> destination)
		{
			MARKER.CopyTo(destination);
			return MARKER.Length;
		}
	}
}
