// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>
/// What goes over the connection where two mail libraries could differ: how an address is read, who is named in the envelope,
/// and when TLS is used.
/// </summary>
public abstract partial class EmailSenderContractTests
{
	// Each list is made distinct on its own. How often the envelope names an address that is in several lists differs between
	// the senders: every server that gets the name once delivers it, and each sender states what it does.
	[Fact]
	public async Task SendEmailV1Async_WithAnAddressInToAndCc_NamesItAsTheSenderDoes()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Steps(provider).SendEmailV1Async(Request() with { Cc = ["ONE@example.com"] }, cancellationToken: Token).ConfigureAwait(true);

		SmtpTestMessage message = Assert.Single(server.Messages);
		AssertNamed(timesInLists: 2, message.Recipients);
		Assert.Contains("one@example.com", message.Content.Header("To"), StringComparison.OrdinalIgnoreCase);
		Assert.Contains("one@example.com", message.Content.Header("Cc"), StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public async Task SendEmailV2Async_WithAnAddressInToCcAndBcc_NamesItAsTheSenderDoes()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Send(provider, RequestV2() with { Cc = ["ONE@example.com"], Bcc = ["one@example.com"] }).ConfigureAwait(true);

		SmtpTestMessage message = Assert.Single(server.Messages);
		AssertNamed(timesInLists: 3, message.Recipients);
		Assert.Null(message.Content.Header("Bcc"));
	}

	// One entry may hold a list, as MailAddressCollection reads it.
	[Fact]
	public async Task SendEmailV2Async_WithAListInOneEntry_DeliversToEveryAddressOfIt()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Send(provider, RequestV2() with { To = ["one@example.com, two@example.com"], Bcc = ["three@example.com,four@example.com"] })
			.ConfigureAwait(true);

		SmtpTestMessage message = Assert.Single(server.Messages);
		Assert.Equal(["four@example.com", "one@example.com", "three@example.com", "two@example.com"], Sorted(message.Recipients));
		Assert.Contains("two@example.com", message.Content.Header("To"), StringComparison.Ordinal);
		Assert.DoesNotContain("three@example.com", message.Raw, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public async Task SendEmailV1Async_WithAListInOneEntry_DeliversToEveryAddressOfIt()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Steps(provider).SendEmailV1Async(Request() with { To = ["one@example.com, two@example.com"] }, cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(["one@example.com", "two@example.com"], Sorted(Assert.Single(server.Messages).Recipients));
	}

	// The sender is one address. MailAddress reads the last one of a list as the address and what is before it as its display
	// name, so every sender does the same with such a value.
	[Fact]
	public async Task SendEmailV2Async_WithAListAsTheSender_SendsFromItsLastAddress()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Send(provider, RequestV2() with { From = "one@example.com, two@example.com" }).ConfigureAwait(true);

		SmtpTestMessage message = Assert.Single(server.Messages);
		Assert.Equal("two@example.com", message.Sender);
		Assert.Contains("<two@example.com>", message.Content.Header("From"), StringComparison.Ordinal);
	}

	[Fact]
	public async Task SendEmailV2Async_WithADisplayName_NamesItInTheHeaderOnly()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Send(provider, RequestV2() with { To = ["Jane Doe <one@example.com>"] }).ConfigureAwait(true);

		SmtpTestMessage message = Assert.Single(server.Messages);
		Assert.Equal(["one@example.com"], message.Recipients);
		Assert.Contains("Jane Doe", message.Content.Header("To"), StringComparison.Ordinal);
		Assert.Contains("<one@example.com>", message.Content.Header("To"), StringComparison.Ordinal);
	}

	// UseSSL off means no TLS at all, also where the server offers it.
	[Fact]
	public async Task SendEmailV1Async_WithoutUseSslAgainstAServerThatOffersStartTls_DoesNotStartIt()
	{
		SmtpTestServer server = new(offerStartTls: true);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Steps(provider).SendEmailV1Async(Request(), cancellationToken: Token).ConfigureAwait(true);

		Assert.DoesNotContain(server.Commands, static command => command.StartsWith("STARTTLS", StringComparison.OrdinalIgnoreCase));
		Assert.Single(server.Messages);
	}

	// A server that refuses STARTTLS, or whose certificate the system does not trust, gets neither the credential nor the message.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendEmailV2Async_WhenTlsCannotBeStarted_SendsNothing(bool untrustedCertificate)
	{
		using X509Certificate2? certificate = untrustedCertificate ? SelfSignedCertificate() : null;
		SmtpTestServer server = new(offerSignIn: true, offerStartTls: true, certificate: certificate);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server, static settings => RequireTls(settings, withCredential: true));

		await Assert.ThrowsAsync<StepFailureException>(() => Send(provider, RequestV2())).ConfigureAwait(true);

		Assert.Contains("STARTTLS", server.Commands);
		AssertNothingSent(server);
	}

	// The step fails either way. Who has the message already differs between the senders, and each states what it does.
	[Fact]
	public async Task SendEmailV2Async_WithOneRecipientRefused_FailsTheStep()
	{
		SmtpTestServer server = new(rejectedRecipient: "refused@example.com");
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Assert.ThrowsAsync<StepFailureException>(
			() => Send(provider, RequestV2() with { To = ["one@example.com", "refused@example.com"] })).ConfigureAwait(true);

		Assert.Equal(DeliversToTheOthersWhenARecipientIsRefused ? ["one@example.com"] : [], server.Messages.SelectMany(static message => message.Recipients));
	}

	/// <summary>Gets whether the envelope names an address once for each of To, Cc and Bcc that holds it, or only once.</summary>
	protected abstract bool NamesARecipientOnceForEachList { get; }

	/// <summary>Gets whether the sender delivers to the accepted recipients before it fails for a refused one.</summary>
	protected abstract bool DeliversToTheOthersWhenARecipientIsRefused { get; }

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendEmailAsync_OfEitherVersion_IsCountedOnceWithItsOutcome(bool rejectRecipients)
	{
		SmtpTestServer server = new(rejectRecipients);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using CountingMeterFactory meters = new();
		using ServiceProvider provider = Provider(server.Port, meters: meters);

		Exception? first = await Record.ExceptionAsync(() => Steps(provider).SendEmailV1Async(Request(), cancellationToken: Token)).ConfigureAwait(true);
		Exception? second = await Record.ExceptionAsync(() => Send(provider, RequestV2())).ConfigureAwait(true);

		Assert.Equal(rejectRecipients, first is StepFailureException);
		Assert.Equal(rejectRecipients, second is StepFailureException);
		Assert.Equal(2, meters.Total("step.send_email.runs"));
		Assert.Equal(rejectRecipients ? 2 : 0, meters.Total("step.send_email.failures"));
		Assert.Equal(0, meters.Total("step.send_email.active"));
	}

	[Theory]
	[InlineData("From")]
	[InlineData("To")]
	[InlineData("Bcc")]
	[InlineData("ReplyTo")]
	public async Task SendEmailV2Async_WithANonAsciiLocalPartAndNoSmtpUtf8_DeliversNothing(string field)
	{
		const string Address = "j\u00f6rg@example.com";
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);
		EmailNotificationDataV2 request = field switch
		{
			"From" => RequestV2() with { From = Address },
			"To" => RequestV2() with { To = [Address] },
			"Bcc" => RequestV2() with { Bcc = [Address] },
			_ => RequestV2() with { ReplyTo = [Address] },
		};

		await Assert.ThrowsAsync<StepFailureException>(() => Send(provider, request)).ConfigureAwait(true);

		// SmtpClient sees a Reply-To only when it writes the header, after DATA, and never ends the message
		Assert.Empty(server.Messages);
	}

	[Fact]
	public async Task SendEmailV2Async_WithANonAsciiDomain_NamesItInItsAsciiForm()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Send(provider, RequestV2() with { To = ["one@b\u00fccher.example"] }).ConfigureAwait(true);

		Assert.Equal(["one@xn--bcher-kva.example"], Assert.Single(server.Messages).Recipients);
	}

	// The server has the message. A step that fails now is retried and sends it a second time.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendEmailV2Async_WhenTheGoodbyeFails_SucceedsForTheAcceptedMessage(bool unanswered)
	{
		SmtpTestServer server = new(goodbye: unanswered ? SmtpGoodbye.Unanswered : SmtpGoodbye.HangUp);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Send(provider, RequestV2()).WaitAsync(TimeSpan.FromSeconds(30), Token).ConfigureAwait(true);

		Assert.Single(server.Messages);
	}

	private void AssertNamed(int timesInLists, IReadOnlyList<string> recipients)
	{
		Assert.Equal(NamesARecipientOnceForEachList ? timesInLists : 1, recipients.Count);
		Assert.All(recipients, static recipient => Assert.Equal("one@example.com", recipient, ignoreCase: true));
	}

	private static string[] Sorted(IEnumerable<string> addresses) => [.. addresses.Order(StringComparer.Ordinal)];

	// Exported and loaded again, because Windows cannot serve TLS with the ephemeral key of a certificate made in memory
	private static X509Certificate2 SelfSignedCertificate()
	{
		using RSA key = RSA.Create(2048);
		CertificateRequest request = new("CN=127.0.0.1", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(1));
		return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), password: null);
	}
}
