// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Mail.Internal;

namespace GoldBull.DTFx.Activities.Mail;

/// <summary>
/// Delivery tests of <see cref="SmtpEmailActivities.SendEmailV1Async(EmailNotificationDataV1)"/> against a <see cref="FakeSmtpServer"/> on the loopback interface: what the SMTP client puts on the wire, and how a failure surfaces.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SmtpDeliveryTests : IDisposable
{
	private readonly TestMeterFactory _meterFactory = new();

	/// <inheritdoc/>
	public void Dispose() => _meterFactory.Dispose();

	private SmtpEmailActivities CreateActivities(int port, ILogger<SmtpEmailActivities>? logger = null)
		=> new(new SmtpSettings { Host = IPAddress.Loopback.ToString(), Port = port }, logger, _meterFactory);

	/// <summary>
	/// Verifies that a plain-text notification reaches the server with the sender, every recipient, the subject and the body.
	/// </summary>
	[Fact]
	public async Task SendEmailV1Async_WithAPlainBody_DeliversTheEnvelopeAndTheMessage()
	{
		// Arrange
		await using FakeSmtpServer server = FakeSmtpServer.Start();
		SmtpEmailActivities activities = CreateActivities(server.Port);
		string[] to = ["ada@example.test", "grace@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Weekly report", "Hello team.");

		// Act
		await activities.SendEmailV1Async(request);
		FakeSmtpServer.ReceivedMail mail = await server.WaitForMailAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["MAIL FROM:<sender@example.test>"], mail.CommandsStartingWith("MAIL FROM:"));
		Assert.Equal(["RCPT TO:<ada@example.test>", "RCPT TO:<grace@example.test>"], mail.CommandsStartingWith("RCPT TO:"));
		Assert.Equal("sender@example.test", mail.Header("From"));
		Assert.Equal("ada@example.test, grace@example.test", mail.Header("To"));
		Assert.Equal("Weekly report", mail.Header("Subject"));
		Assert.StartsWith("text/plain", mail.Header("Content-Type"), StringComparison.OrdinalIgnoreCase);
		Assert.Equal("Hello team.", mail.Body);
	}

	/// <summary>
	/// Verifies that a body line that starts with a dot arrives as it was written: the client doubles the leading dot on the wire and the server takes the added one away again.
	/// </summary>
	[Fact]
	public async Task SendEmailV1Async_WithABodyLineThatStartsWithADot_DeliversItAsWritten()
	{
		// Arrange
		await using FakeSmtpServer server = FakeSmtpServer.Start();
		SmtpEmailActivities activities = CreateActivities(server.Port);
		string[] to = ["ada@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Weekly report", ".hidden settings");

		// Act
		await activities.SendEmailV1Async(request);
		FakeSmtpServer.ReceivedMail mail = await server.WaitForMailAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(".hidden settings", mail.Body);
	}

	/// <summary>
	/// Verifies that a notification flagged as HTML is sent with an HTML content type.
	/// </summary>
	[Fact]
	public async Task SendEmailV1Async_WithAnHtmlBody_SendsAnHtmlContentType()
	{
		// Arrange
		await using FakeSmtpServer server = FakeSmtpServer.Start();
		SmtpEmailActivities activities = CreateActivities(server.Port);
		string[] to = ["ada@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Weekly report", "<p>Hello team.</p>", IsBodyHtml: true);

		// Act
		await activities.SendEmailV1Async(request);
		FakeSmtpServer.ReceivedMail mail = await server.WaitForMailAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.StartsWith("text/html", mail.Header("Content-Type"), StringComparison.OrdinalIgnoreCase);
		Assert.Equal("<p>Hello team.</p>", mail.Body);
	}

	/// <summary>
	/// Verifies that copy and reply-to recipients are sent once each, the copies also as envelope recipients, and that the reply-to addresses are not.
	/// </summary>
	[Fact]
	public async Task SendEmailV1Async_WithRepeatedCopyAndReplyToAddresses_SendsEachOnce()
	{
		// Arrange
		await using FakeSmtpServer server = FakeSmtpServer.Start();
		SmtpEmailActivities activities = CreateActivities(server.Port);
		string[] to = ["ada@example.test"];
		string[] cc = ["ops@example.test", "OPS@example.test"];
		string[] replyTo = ["help@example.test", "HELP@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Weekly report", "Hello team.", Cc: cc, ReplyTo: replyTo);

		// Act
		await activities.SendEmailV1Async(request);
		FakeSmtpServer.ReceivedMail mail = await server.WaitForMailAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["RCPT TO:<ada@example.test>", "RCPT TO:<ops@example.test>"], mail.CommandsStartingWith("RCPT TO:"));
		Assert.Equal("ops@example.test", mail.Header("Cc"));
		Assert.Equal("help@example.test", mail.Header("Reply-To"));
	}

	/// <summary>
	/// Verifies that copy recipients are enough: a notification without a direct recipient is delivered to them.
	/// </summary>
	/// <param name="withEmptyList">Whether the direct recipients are an empty list rather than missing.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendEmailV1Async_WithOnlyCopyRecipients_DeliversToThem(bool withEmptyList)
	{
		// Arrange
		await using FakeSmtpServer server = FakeSmtpServer.Start();
		SmtpEmailActivities activities = CreateActivities(server.Port);
		string[] cc = ["ops@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", withEmptyList ? [] : null!, "Weekly report", "Hello team.", Cc: cc);

		// Act
		await activities.SendEmailV1Async(request);
		FakeSmtpServer.ReceivedMail mail = await server.WaitForMailAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["RCPT TO:<ops@example.test>"], mail.CommandsStartingWith("RCPT TO:"));
		Assert.Equal("ops@example.test", mail.Header("Cc"));
		Assert.Equal("Hello team.", mail.Body);
	}

	/// <summary>
	/// Verifies that a notification without a recipient is refused with an argument error before anything is sent: it is not a delivery failure, so nothing is logged.
	/// </summary>
	[Fact]
	public async Task SendEmailV1Async_WithoutRecipients_ThrowsArgumentException()
	{
		// Arrange
		await using FakeSmtpServer server = FakeSmtpServer.Start();
		CapturingLogger<SmtpEmailActivities> logger = new();
		SmtpEmailActivities activities = CreateActivities(server.Port, logger);
		string[] to = [];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Weekly report", "Hello team.");

		// Act
		ArgumentException thrown = await Assert.ThrowsAsync<ArgumentException>(() => activities.SendEmailV1Async(request));

		// Assert
		Assert.Equal("request", thrown.ParamName);
		Assert.Empty(logger.Entries);
	}

	/// <summary>
	/// Verifies that an address that is not an email address fails the activity with the format error, logs it once and sends nothing.
	/// </summary>
	[Fact]
	public async Task SendEmailV1Async_WithAnInvalidSender_FailsWithDurableTaskFailureExceptionAndLogsTheError()
	{
		// Arrange
		CapturingLogger<SmtpEmailActivities> logger = new();
		SmtpEmailActivities activities = CreateActivities(FakeSmtpServer.ReserveClosedPort(), logger);
		string[] to = ["ada@example.test"];
		EmailNotificationDataV1 request = new("not an address", to, "Weekly report", "Hello team.");

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendEmailV1Async(request));

		// Assert
		FormatException inner = Assert.IsType<FormatException>(thrown.InnerException);
		Assert.Equal(inner.Message, thrown.Message);
		CapturingLogger<SmtpEmailActivities>.LogEntry entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Error, entry.Level);
		Assert.Same(inner, entry.Exception);
		Assert.Contains(inner.Message, entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a server that cannot be reached fails the activity with the transport error as the cause.
	/// </summary>
	[Fact]
	public async Task SendEmailV1Async_WhenTheServerRefusesTheConnection_FailsWithDurableTaskFailureException()
	{
		// Arrange
		CapturingLogger<SmtpEmailActivities> logger = new();
		SmtpEmailActivities activities = CreateActivities(FakeSmtpServer.ReserveClosedPort(), logger);
		string[] to = ["ada@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Weekly report", "Hello team.");

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendEmailV1Async(request));

		// Assert
		SmtpException inner = Assert.IsType<SmtpException>(thrown.InnerException);
		Assert.Equal(inner.Message, thrown.Message);
		Assert.Single(logger.Entries);
	}

	/// <summary>
	/// Verifies that the SSL setting reaches the SMTP client: a server that does not offer STARTTLS is refused when the settings ask for an encrypted connection, where the same server accepts a plain one.
	/// </summary>
	[Fact]
	public async Task SendEmailV1Async_WithSslAgainstAServerWithoutStartTls_FailsWithDurableTaskFailureException()
	{
		// Arrange
		await using FakeSmtpServer server = FakeSmtpServer.Start();
		SmtpSettings settings = new() { Host = IPAddress.Loopback.ToString(), Port = server.Port, UseSSL = true };
		SmtpEmailActivities activities = new(settings, logger: null, _meterFactory);
		string[] to = ["ada@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Weekly report", "Hello team.");

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendEmailV1Async(request));

		// Assert
		Assert.IsType<SmtpException>(thrown.InnerException);
	}

	/// <summary>
	/// Verifies that a missing logger does not hide the failure.
	/// </summary>
	[Fact]
	public async Task SendEmailV1Async_WithoutALogger_StillFailsWithDurableTaskFailureException()
	{
		// Arrange
		SmtpEmailActivities activities = CreateActivities(FakeSmtpServer.ReserveClosedPort());
		string[] to = ["ada@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Weekly report", "Hello team.");

		// Act and Assert
		await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendEmailV1Async(request));
	}
}
