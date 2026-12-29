// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>
/// What every registration of <see cref="IEmailSteps"/> does, seen from the other end of an SMTP connection. A sender package
/// derives from this class and registers its steps. The version 1 cases state the behaviour the <c>SmtpClient</c> steps have,
/// which any other sender has to match.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract partial class EmailSenderContractTests
{
	private const string PASSWORD = "not-a-real-password";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task SendEmailV1Async_WithAPlainBody_DeliversTheEnvelopeAndTheMessage()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);
		EmailNotificationDataV1 request = new("sender@example.com", ["one@example.com", "two@example.com"], "A subject", "A body");

		await Steps(provider).SendEmailV1Async(request, cancellationToken: Token).ConfigureAwait(true);

		SmtpTestMessage message = Assert.Single(server.Messages);
		Assert.Equal("sender@example.com", message.Sender);
		Assert.Equal(["one@example.com", "two@example.com"], message.Recipients);
		MimeTestPart content = message.Content;
		Assert.Contains("sender@example.com", content.Header("From"), StringComparison.Ordinal);
		Assert.Contains("two@example.com", content.Header("To"), StringComparison.Ordinal);
		Assert.Equal("A subject", content.Header("Subject"));
		Assert.Equal("text/plain", content.TextBody.MediaType);
		Assert.Equal("A body", content.TextBody.Text);
	}

	[Fact]
	public async Task SendEmailV1Async_WithAnHtmlBody_DeliversItAsHtml()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);
		EmailNotificationDataV1 request = new("sender@example.com", ["one@example.com"], "Subject", "<p>Hello</p>", IsBodyHtml: true);

		await Steps(provider).SendEmailV1Async(request, cancellationToken: Token).ConfigureAwait(true);

		MimeTestPart body = Assert.Single(server.Messages).Content.TextBody;
		Assert.Equal("text/html", body.MediaType);
		Assert.Equal("<p>Hello</p>", body.Text);
	}

	[Fact]
	public async Task SendEmailV1Async_WithCopyAndReplyToAddresses_NamesEachOnce()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);
		EmailNotificationDataV1 request = new("sender@example.com", ["one@example.com", "ONE@example.com"], "Subject", "Body",
			Cc: ["copy@example.com", "Copy@example.com"], ReplyTo: ["reply@example.com", "REPLY@example.com"]);

		await Steps(provider).SendEmailV1Async(request, cancellationToken: Token).ConfigureAwait(true);

		SmtpTestMessage message = Assert.Single(server.Messages);
		Assert.Equal(["one@example.com", "copy@example.com"], message.Recipients);
		Assert.Equal("copy@example.com", message.Content.Header("Cc"));
		Assert.Equal("reply@example.com", message.Content.Header("Reply-To"));
	}

	[Fact]
	public async Task SendEmailV1Async_WithoutACredential_DoesNotSignIn()
	{
		SmtpTestServer server = new(offerSignIn: true);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Steps(provider).SendEmailV1Async(Request(), cancellationToken: Token).ConfigureAwait(true);

		Assert.DoesNotContain(server.Commands, static command => command.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase));
		Assert.Single(server.Messages);
	}

	[Fact]
	public async Task SendEmailV1Async_RejectedByTheServer_ThrowsStepFailureException()
	{
		SmtpTestServer server = new(rejectRecipients: true);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Assert.ThrowsAsync<StepFailureException>(() => Steps(provider).SendEmailV1Async(Request(), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Empty(server.Messages);
	}

	[Fact]
	public async Task SendEmailV1Async_WithoutARecipient_FailsBeforeAnyConnection()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Assert.ThrowsAsync<StepFailureException>(
			() => Steps(provider).SendEmailV1Async(Request() with { To = [] }, cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal(0, await server.CountConnectionsAsync(Token).ConfigureAwait(true));
	}

	// Version 1 refuses these because the address and subject types of the base class library do (RFC 5322 does not allow a
	// bare CR or LF in a header). A line break that got through would let the input add headers or recipients.
	[Theory]
	[InlineData("From", "\r\n")]
	[InlineData("From", "\n")]
	[InlineData("To", "\r\n")]
	[InlineData("To", "\n")]
	[InlineData("Cc", "\r\n")]
	[InlineData("ReplyTo", "\r\n")]
	[InlineData("Subject", "\r\n")]
	[InlineData("Subject", "\r")]
	[InlineData("Subject", "\n")]
	public async Task SendEmailV1Async_WithALineBreakInAHeaderValue_FailsBeforeAnyConnection(string field, string lineBreak)
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);
		string address = $"one@example.com{lineBreak}Bcc: added@example.com";
		EmailNotificationDataV1 request = field switch
		{
			"From" => Request() with { From = address },
			"To" => Request() with { To = [address] },
			"Cc" => Request() with { Cc = [address] },
			"ReplyTo" => Request() with { ReplyTo = [address] },
			_ => Request() with { Subject = $"Subject{lineBreak}Bcc: added@example.com" },
		};

		await Assert.ThrowsAsync<StepFailureException>(() => Steps(provider).SendEmailV1Async(request, cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal(0, await server.CountConnectionsAsync(Token).ConfigureAwait(true));
	}

	// UseSSL means that STARTTLS is required: nothing of the credential or the message goes to a server that does not offer it.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendEmailV1Async_WithUseSslAgainstAServerWithoutStartTls_SendsNothing(bool withCredential)
	{
		SmtpTestServer server = new(offerSignIn: true);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server, settings => RequireTls(settings, withCredential));

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => Steps(provider).SendEmailV1Async(Request(), cancellationToken: Token)).ConfigureAwait(true);

		Assert.DoesNotContain(PASSWORD, thrown.ToString(), StringComparison.Ordinal);
		AssertNothingSent(server);
	}

	[Fact]
	public void Resolving_WithACredentialAndNoTls_IsRefused()
	{
		using ServiceProvider provider = Provider(port: 25, static settings => settings.Credential = new NetworkCredential("user", PASSWORD));

		OptionsValidationException thrown = Assert.Throws<OptionsValidationException>(() => Steps(provider));

		Assert.DoesNotContain(PASSWORD, thrown.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SendEmailV1Async_AgainstASilentServerWithASendTimeout_ThrowsStepFailureException()
	{
		SmtpTestServer server = new(silent: true);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server, static settings => settings.SendTimeout = TimeSpan.FromMilliseconds(50));

		await Assert.ThrowsAsync<StepFailureException>(() => Steps(provider).SendEmailV1Async(Request(), cancellationToken: Token)).ConfigureAwait(true);
	}

	[Fact]
	public async Task SendEmailV1Async_CanceledByTheCaller_ThrowsOperationCanceledException()
	{
		SmtpTestServer server = new(silent: true);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);
		using CancellationTokenSource caller = new();

		Task send = Steps(provider).SendEmailV1Async(Request(), cancellationToken: caller.Token);
		await caller.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => send).ConfigureAwait(true);
	}

	[Fact]
	public async Task EmailDataToTextV1Async_WithAnHtmlBody_ReturnsTheHeadersAndTheText()
	{
		using ServiceProvider provider = Provider(port: 25);
		EmailNotificationDataV1 request = new("sender@example.com", ["one@example.com"], "A subject", "<p>Hello</p>", IsBodyHtml: true, Cc: ["copy@example.com"]);

		string text = await Steps(provider).EmailDataToTextV1Async(request).ConfigureAwait(true);

		Assert.Contains("From: sender@example.com", text, StringComparison.Ordinal);
		Assert.Contains("To: one@example.com", text, StringComparison.Ordinal);
		Assert.Contains("CC: copy@example.com", text, StringComparison.Ordinal);
		Assert.Contains("Subject: A subject", text, StringComparison.Ordinal);
		Assert.Contains("Hello", text, StringComparison.Ordinal);
		Assert.DoesNotContain("<p>", text, StringComparison.Ordinal);
	}

	/// <summary>Registers the email steps of the sender under test, without a service key.</summary>
	/// <param name="builder">The builder of a host that has <see cref="SmtpSettings"/> configured.</param>
	protected abstract void AddEmailSteps(IWorkflowWorkerBuilder builder);

	private static IEmailSteps Steps(ServiceProvider provider) => provider.GetRequiredService<IEmailSteps>();

	private static EmailNotificationDataV1 Request() => new("sender@example.com", ["one@example.com"], "Subject", "Body");

	private static void RequireTls(SmtpSettings settings, bool withCredential)
	{
		settings.UseSSL = true;
		settings.Credential = withCredential ? new NetworkCredential("user", PASSWORD) : null;
	}

	private static void AssertNothingSent(SmtpTestServer server)
	{
		Assert.DoesNotContain(server.Commands, static command => command.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase));
		Assert.DoesNotContain(server.Commands, static command => command.StartsWith("MAIL", StringComparison.OrdinalIgnoreCase));
		Assert.Empty(server.Messages);
	}

	private ServiceProvider Provider(SmtpTestServer server, Action<SmtpSettings>? configure = null) => Provider(server.Port, configure);

	private ServiceProvider Provider(int port, Action<SmtpSettings>? configure = null, RecordingLoggerFactory? log = null, IMeterFactory? meters = null)
	{
		ServiceCollection services = [];
		if (meters is not null)
		{
			services.AddSingleton(meters);
		}

		if (log is not null)
		{
			services.AddSingleton<ILoggerFactory>(log);
			services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		}

		services.Configure<SmtpSettings>(settings =>
		{
			settings.Host = "127.0.0.1";
			settings.Port = port;
			configure?.Invoke(settings);
		});
		AddEmailSteps(new RecordingStepWorkerBuilder(services));
		return services.BuildServiceProvider();
	}
}
