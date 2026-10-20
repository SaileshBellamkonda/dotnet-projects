// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="OpsRotaPlusEmailNotificationService.SendEmailAsync"/> validates its input before ever
/// reaching Microsoft Graph.
/// </summary>
/// <remarks>
/// Scoped to input validation only - this repo has no live Microsoft Graph tenant to send against in CI, so the
/// actual send path is not exercised here. Constructing the service with placeholder credentials is safe for
/// these tests specifically because every case asserted here throws before the service ever calls
/// <c>GraphServiceClient.Users[...].SendMail.PostAsync</c>, and building a <see cref="GraphServiceClient"/> itself
/// makes no network call.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusEmailNotificationServiceTests
{
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Test-only GraphServiceClient with no requests ever sent; every case exercised here throws before the service reaches it.")]
	private static OpsRotaPlusEmailNotificationService CreateService(ILogger<OpsRotaPlusEmailNotificationService>? logger = null, IRedactorProvider? redactorProvider = null, GraphServiceClient? client = null)
	{
		ClientSecretCredential credential = new("tenant-id", "client-id", "client-secret");
		GraphServiceClient graphServiceClient = client ?? new(credential, ["https://graph.microsoft.com/.default"]);
		OpsRotaPlusOutlookOptions options = new()
		{
			TenantId = "tenant-id",
			ClientId = "client-id",
			ClientSecret = "client-secret",
			SenderUserPrincipalName = "notifications@example.invalid",
		};

		return new OpsRotaPlusEmailNotificationService(graphServiceClient, options, logger ?? NullLogger<OpsRotaPlusEmailNotificationService>.Instance, redactorProvider);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendEmailAsync_WithAMissingToEmail_ThrowsArgumentException(string? toEmail)
	{
		OpsRotaPlusEmailNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendEmailAsync(toEmail!, "subject", "body", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendEmailAsync_WithAMissingSubject_ThrowsArgumentException(string? subject)
	{
		OpsRotaPlusEmailNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendEmailAsync("user@example.com", subject!, "body", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendEmailAsync_WithAMissingBody_ThrowsArgumentException(string? body)
	{
		OpsRotaPlusEmailNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendEmailAsync("user@example.com", "subject", body!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("notanemail")]
	[InlineData("missing-at-sign.example.com")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendEmailAsync_WithAMalformedToEmail_ThrowsFormatException(string toEmail)
	{
		OpsRotaPlusEmailNotificationService service = CreateService();

		await Assert.ThrowsAsync<FormatException>(
			() => service.SendEmailAsync(toEmail, "subject", "body", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendEmailAsync_WhenTheSendFails_LogsTheRedactedRecipientOnly()
	{
		const string RECIPIENT = "jsmith@example.com";
		RecordingLogger<OpsRotaPlusEmailNotificationService> logger = new();
		using RefusingHandler handler = new();
		using HttpClient httpClient = new(handler);
		using GraphServiceClient unreachable = new(httpClient);
		OpsRotaPlusEmailNotificationService service = CreateService(logger, new MarkerRedaction(), unreachable);

		await Assert.ThrowsAnyAsync<Exception>(
			() => service.SendEmailAsync(RECIPIENT, "subject", "body", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		string entry = Assert.Single(logger.Entries);
		Assert.Contains(MarkerRedaction.MARKER, entry, StringComparison.Ordinal);
		Assert.DoesNotContain(RECIPIENT, entry, StringComparison.Ordinal);
	}

	/// <summary>Refuses every request, so nothing leaves the process.</summary>
	private sealed class RefusingHandler : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> Task.FromException<HttpResponseMessage>(new HttpRequestException("Microsoft Graph is not reachable in a test."));
	}

	/// <summary>Keeps every log entry as its message followed by its exception.</summary>
	private sealed class RecordingLogger<T> : ILogger<T>
	{
		public List<string> Entries { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Entries.Add(formatter(state, exception) + exception);
	}

	/// <summary>Redacts the EmailAddress classification to a marker and leaves every other value as it is.</summary>
	private sealed class MarkerRedaction : Redactor, IRedactorProvider
	{
		public const string MARKER = "<masked-recipient>";

		public Redactor GetRedactor(DataClassificationSet classifications)
			=> classifications.Equals(new DataClassificationSet(Taxonomy.EmailAddress)) ? this : NullRedactor.Instance;

		public override int GetRedactedLength(ReadOnlySpan<char> input) => MARKER.Length;

		public override int Redact(ReadOnlySpan<char> source, Span<char> destination)
		{
			MARKER.CopyTo(destination);
			return MARKER.Length;
		}
	}
}
