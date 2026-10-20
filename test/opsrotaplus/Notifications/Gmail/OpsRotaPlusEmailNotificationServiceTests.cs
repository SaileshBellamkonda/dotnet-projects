// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="OpsRotaPlusEmailNotificationService.SendEmailAsync"/> validates its input before ever
/// reaching the Gmail API.
/// </summary>
/// <remarks>
/// Scoped to input validation only - this repo has no live Google Workspace tenant to send against in CI, so the
/// actual send path is not exercised here. <see cref="CreateService"/> generates a real, throwaway RSA key pair
/// (not a live credential) purely so <see cref="ServiceAccountCredential.Initializer.FromPrivateKey"/> - which
/// parses its input - succeeds during test setup; building a <see cref="GmailService"/> itself makes no network
/// call.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusEmailNotificationServiceTests
{
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Test-only GmailService with no requests ever sent; every case exercised here throws before the service reaches it.")]
	private static OpsRotaPlusEmailNotificationService CreateService(string senderEmail = "notifications@example.invalid", ILogger<OpsRotaPlusEmailNotificationService>? logger = null, IRedactorProvider? redactorProvider = null, GmailService? client = null)
	{
		using RSA rsa = RSA.Create(2048);
		string privateKey = rsa.ExportPkcs8PrivateKeyPem();

		ServiceAccountCredential.Initializer initializer = new("service-account@example-project.iam.gserviceaccount.com")
		{
			Scopes = [GmailService.Scope.GmailSend],
			User = "notifications@example.invalid",
		};
		ServiceAccountCredential credential = new(initializer.FromPrivateKey(privateKey));
		GmailService gmailService = client ?? new(new BaseClientService.Initializer
		{
			HttpClientInitializer = credential,
			ApplicationName = "OpsRotaPlus.Tests",
		});

		OpsRotaPlusGmailOptions options = new()
		{
			ServiceAccountEmail = "service-account@example-project.iam.gserviceaccount.com",
			PrivateKey = privateKey,
			SenderEmail = senderEmail,
		};

		return new OpsRotaPlusEmailNotificationService(gmailService, options, logger ?? NullLogger<OpsRotaPlusEmailNotificationService>.Instance, redactorProvider);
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

	[Theory]
	[InlineData("hello\r\nBcc: attacker@example.invalid")]
	[InlineData("hello\nBcc: attacker@example.invalid")]
	[InlineData("hello\rBcc: attacker@example.invalid")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateRawMessage_WithALineBreakInTheSubject_ThrowsArgumentException(string subject)
	{
		OpsRotaPlusEmailNotificationService service = CreateService();

		Assert.Throws<ArgumentException>(() => service.CreateRawMessage("user@example.com", subject, "body"));
	}

	[Theory]
	[InlineData("user@example.com\r\nBcc: attacker@example.invalid")]
	[InlineData("user@example.com\nBcc: attacker@example.invalid")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateRawMessage_WithALineBreakInTheRecipient_ThrowsArgumentException(string toAddress)
	{
		OpsRotaPlusEmailNotificationService service = CreateService();

		Assert.Throws<ArgumentException>(() => service.CreateRawMessage(toAddress, "subject", "body"));
	}

	[Theory]
	[InlineData("notifications@example.invalid\r\nBcc: attacker@example.invalid")]
	[InlineData("notifications@example.invalid\nBcc: attacker@example.invalid")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateRawMessage_WithALineBreakInTheSender_ThrowsArgumentException(string senderEmail)
	{
		OpsRotaPlusEmailNotificationService service = CreateService(senderEmail);

		Assert.Throws<ArgumentException>(() => service.CreateRawMessage("user@example.com", "subject", "body"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateRawMessage_WithOrdinaryInput_KeepsTheHeaders()
	{
		OpsRotaPlusEmailNotificationService service = CreateService();

		string message = DecodeMessage(service.CreateRawMessage("user@example.com", "Disk almost full", "body"));
		string[] headers = SplitMessage(message).Headers;

		Assert.Contains("From: notifications@example.invalid", headers);
		Assert.Contains("To: user@example.com", headers);
		Assert.Contains("Subject: Disk almost full", headers);
		Assert.Contains("MIME-Version: 1.0", headers);
		Assert.Contains("Content-Type: text/plain; charset=\"UTF-8\"", headers);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateRawMessage_WithANonAsciiBody_EncodesTheBodyAndDeclaresIt()
	{
		OpsRotaPlusEmailNotificationService service = CreateService();
		string body = "Alert \u2014 caf\u00e9 d\u00e9j\u00e0 vu\r\nline two\r\n.\r\nBcc: attacker@example.invalid " + new string('x', 200);

		string message = DecodeMessage(service.CreateRawMessage("user@example.com", "subject", body));
		(string[] headers, string encodedBody) = SplitMessage(message);

		Assert.Contains("Content-Transfer-Encoding: base64", headers);
		Assert.All(encodedBody, c => Assert.True(c < 128, "The encoded body must be 7-bit."));
		Assert.All(encodedBody.Split("\r\n", StringSplitOptions.RemoveEmptyEntries), line => Assert.True(line.Length <= 76, "A base64 line must not exceed 76 characters."));
		Assert.Equal(body, Encoding.UTF8.GetString(Convert.FromBase64String(encodedBody)));
	}

	/// <summary>Reverses the base64url encoding <see cref="OpsRotaPlusEmailNotificationService.CreateRawMessage"/> applies to the whole message.</summary>
	private static string DecodeMessage(string raw) => Encoding.UTF8.GetString(Base64Url.DecodeFromChars(raw));

	/// <summary>Splits a decoded message at the first blank line into its header lines and its body.</summary>
	private static (string[] Headers, string Body) SplitMessage(string message)
	{
		int separator = message.IndexOf("\r\n\r\n", StringComparison.Ordinal);

		return (message[..separator].Split("\r\n"), message[(separator + 4)..]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendEmailAsync_WhenTheSendFails_LogsTheRedactedRecipientOnly()
	{
		const string RECIPIENT = "jsmith@example.com";
		RecordingLogger<OpsRotaPlusEmailNotificationService> logger = new();
		// No credential, so no token is fetched, and a loopback port nothing listens on, so the send is refused.
		using GmailService unreachable = new(new BaseClientService.Initializer { BaseUri = "http://127.0.0.1:1/", ApplicationName = "OpsRotaPlus.Tests" });
		OpsRotaPlusEmailNotificationService service = CreateService(logger: logger, redactorProvider: new MarkerRedaction(), client: unreachable);

		await Assert.ThrowsAnyAsync<Exception>(
			() => service.SendEmailAsync(RECIPIENT, "subject", "body", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		string entry = Assert.Single(logger.Entries);
		Assert.Contains(MarkerRedaction.MARKER, entry, StringComparison.Ordinal);
		Assert.DoesNotContain(RECIPIENT, entry, StringComparison.Ordinal);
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
