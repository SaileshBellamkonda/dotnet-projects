// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;

using Microsoft.Extensions.DependencyInjection;

using MimeKit;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Search and read against a real IMAP server.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class MailboxStepsGreenMailTests(GreenMailFixture greenMail) : IClassFixture<GreenMailFixture>
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// Each criterion names one of the three messages, so a criterion that the server did not get would return more
	[Theory]
	[InlineData("none", new[] { 2, 1, 0 })]
	[InlineData("from", new[] { 1 })]
	[InlineData("to", new[] { 2 })]
	[InlineData("subject", new[] { 0 })]
	[InlineData("text", new[] { 1 })]
	[InlineData("from-and-subject", new int[0])]
	[InlineData("since-today", new[] { 2, 1, 0 })]
	[InlineData("since-tomorrow", new int[0])]
	[InlineData("before-today", new int[0])]
	[InlineData("before-tomorrow", new[] { 2, 1, 0 })]
	[InlineData("unseen", new[] { 2, 1, 0 })]
	[InlineData("non-ascii", new[] { 2 })]
	public async Task Searching_FindsTheMessagesThatMatch_TheNewestFirst(string criterion, int[] expected)
	{
		using ServiceProvider provider = Host();
		(string folder, uint uidValidity, IReadOnlyList<uint> uids) = await greenMail.CreateFolderAsync(
			Token,
			Message("first@example.test", "to@example.test", "Invoice 17", "nothing"),
			Message("second@example.test", "to@example.test", "Report", "the quarterly numbers"),
			Message("third@example.test", "other@example.test", "Grüße", "nothing")).ConfigureAwait(true);
		DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
		MailboxSearchRequestV1 all = new("box", folder);
		MailboxSearchRequestV1 request = criterion switch
		{
			"from" => all with { From = "SECOND@" },
			"to" => all with { To = "other@" },
			"subject" => all with { Subject = "invoice" },
			"text" => all with { Text = "quarterly" },
			"from-and-subject" => all with { From = "second@", Subject = "invoice" },
			"since-today" => all with { Since = today },
			"since-tomorrow" => all with { Since = today.AddDays(1) },
			"before-today" => all with { Before = today },
			"before-tomorrow" => all with { Before = today.AddDays(1) },
			"unseen" => all with { UnseenOnly = true },
			"non-ascii" => all with { Subject = "Grüße" },
			_ => all,
		};

		MailboxSearchResultV1 result = await provider.Steps().SearchV1Async(request, cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(expected.Select(index => uids[index]), result.Uids);
		Assert.Equal(uidValidity, result.UidValidity);
		Assert.False(result.Truncated);
	}

	[Fact]
	public async Task Reading_ReturnsTheAddressesTheTextAndTheAttachmentNames_AndChangesNothing()
	{
		using ServiceProvider provider = Host();
		using MimeMessage message = Message("sender@example.test", "to@example.test", "Grüße from the café", "unused");
		message.From.Clear();
		message.From.Add(new MailboxAddress("Jane Doe", "sender@example.test"));
		message.Cc.Add(new MailboxAddress(string.Empty, "copy@example.test"));
		message.ReplyTo.Add(new MailboxAddress(string.Empty, "answers@example.test"));
		message.MessageId = "order-42@example.test";
		message.Date = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.FromHours(2));
		BodyBuilder body = new() { TextBody = "Schöne Grüße.", HtmlBody = "<p>Schöne Grüße.</p>" };
		MimeEntity added = await body.Attachments
			.AddAsync("report.pdf", new MemoryStream([1, 2, 3]), ContentType.Parse("application/pdf"), Token)
			.ConfigureAwait(true);
		// A sender can give a path as the name; it is returned as it is
		added.ContentDisposition!.FileName = "../../report.pdf";
		message.Body = body.ToMessageBody();
		(string folder, uint uidValidity, IReadOnlyList<uint> uids) = await greenMail.CreateFolderAsync(Token, message).ConfigureAwait(true);

		MailboxMessageV1 read = await provider.Steps()
			.ReadV1Async(new MailboxReadRequestV1("box", uids[0], uidValidity, folder), cancellationToken: Token)
			.ConfigureAwait(true);
		MailboxSearchResultV1 unseen = await provider.Steps()
			.SearchV1Async(new MailboxSearchRequestV1("box", folder, UnseenOnly: true), cancellationToken: Token)
			.ConfigureAwait(true);

		Assert.Equal(uids[0], read.Uid);
		Assert.Equal(uidValidity, read.UidValidity);
		Assert.Equal("\"Jane Doe\" <sender@example.test>", Assert.Single(read.From));
		Assert.Equal("to@example.test", Assert.Single(read.To));
		Assert.Equal("copy@example.test", Assert.Single(read.Cc));
		Assert.Equal("answers@example.test", Assert.Single(read.ReplyTo));
		Assert.Equal("Grüße from the café", read.Subject);
		Assert.Equal(message.Date, read.Date);
		Assert.Equal("<order-42@example.test>", read.MessageId);
		Assert.Equal("Schöne Grüße.", read.Body?.Trim());
		Assert.False(read.IsBodyHtml);
		Assert.False(read.BodyTruncated);
		Assert.False(read.MessageTruncated);
		MailboxAttachmentV1 attachment = Assert.Single(read.Attachments);
		Assert.Equal("../../report.pdf", attachment.Name);
		Assert.Equal("application/pdf", attachment.MediaType);
		Assert.Equal(uids[0], Assert.Single(unseen.Uids));
	}

	[Fact]
	public async Task Reading_AMessageWithHtmlOnly_ReturnsTheHtml()
	{
		using ServiceProvider provider = Host();
		using MimeMessage message = Message("a@example.test", "b@example.test", "Html", "unused");
		message.Body = new TextPart("html") { Text = "<p>hello</p>" };
		(string folder, uint uidValidity, IReadOnlyList<uint> uids) = await greenMail.CreateFolderAsync(Token, message).ConfigureAwait(true);

		MailboxMessageV1 read = await provider.Steps()
			.ReadV1Async(new MailboxReadRequestV1("box", uids[0], uidValidity, folder), cancellationToken: Token)
			.ConfigureAwait(true);

		Assert.Equal("<p>hello</p>", read.Body?.Trim());
		Assert.True(read.IsBodyHtml);
		Assert.Empty(read.ReplyTo);
	}

	[Theory]
	[InlineData(null, 1000, 1000)]
	[InlineData(10, 1000, 10)]
	[InlineData(100_000, 1000, 1000)]
	public async Task Reading_CutsTheBodyAtTheLimit(int? requested, int allowed, int expected)
	{
		using ServiceProvider provider = Host(options => options.MaxBodyCharacters = allowed);
		using MimeMessage message = Message("a@example.test", "b@example.test", new string('s', 5_000), new string('x', 20_000));
		(string folder, uint uidValidity, IReadOnlyList<uint> uids) = await greenMail.CreateFolderAsync(Token, message).ConfigureAwait(true);

		MailboxMessageV1 read = await provider.Steps()
			.ReadV1Async(new MailboxReadRequestV1("box", uids[0], uidValidity, folder, requested), cancellationToken: Token)
			.ConfigureAwait(true);

		Assert.Equal(expected, read.Body!.Length);
		Assert.True(read.BodyTruncated);
		Assert.False(read.MessageTruncated);
		Assert.Equal(1000, read.Subject.Length);
	}

	// Only the start of the message is asked for, so a large message neither fails the step nor fills the memory
	[Fact]
	public async Task Reading_AMessageLargerThanTheLimit_ReadsItsStartOnly()
	{
		using ServiceProvider provider = Host(static options => options.MaxMessageBytes = 4096);
		using MimeMessage message = Message("a@example.test", "b@example.test", "Large", string.Concat(Enumerable.Repeat("0123456789\r\n", 1_000_000)));
		(string folder, uint uidValidity, IReadOnlyList<uint> uids) = await greenMail.CreateFolderAsync(Token, message).ConfigureAwait(true);

		MailboxMessageV1 read = await provider.Steps()
			.ReadV1Async(new MailboxReadRequestV1("box", uids[0], uidValidity, folder), cancellationToken: Token)
			.ConfigureAwait(true);

		Assert.Equal("Large", read.Subject);
		Assert.InRange(read.Body!.Length, 1, 4096);
		Assert.True(read.BodyTruncated);
		Assert.True(read.MessageTruncated);
	}

	[Theory]
	[InlineData("validity", "UID validity")]
	[InlineData("uid", "no message with the UID")]
	[InlineData("folder", "no folder")]
	public async Task Reading_WhatIsNotThere_Fails(string wrong, string expected)
	{
		using ServiceProvider provider = Host();
		(string folder, uint uidValidity, IReadOnlyList<uint> uids) =
			await greenMail.CreateFolderAsync(Token, Message("a@example.test", "b@example.test", "One", "text")).ConfigureAwait(true);
		MailboxReadRequestV1 request = new(
			"box",
			wrong == "uid" ? uids[0] + 100 : uids[0],
			wrong == "validity" ? uidValidity + 1 : uidValidity,
			wrong == "folder" ? folder + "-missing" : folder);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().ReadV1Async(request, cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SigningIn_WithAWrongPassword_Fails_AndSaysNothingOfIt()
	{
		using RecordingLoggerFactory log = new();
		const string WRONG = "zq9-wrong-password";
		ServiceCollection services = MailboxHost.Services(MailboxHost.Connection("box", greenMail.RequirePort(), GreenMailFixture.USER, WRONG));
		_ = services.AddSingleton<Microsoft.Extensions.Logging.ILoggerFactory>(log).AddLogging();
		using ServiceProvider provider = services.BuildServiceProvider();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains("sign-in", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(WRONG, exception.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(WRONG, log.Text, StringComparison.Ordinal);
		Assert.Equal(ConnectionFailureReason.Unauthorized, (await TestAsync(provider).ConfigureAwait(true)).Reason);
	}

	[Fact]
	public async Task Testing_AConnectionThatWorks_Succeeds()
	{
		using ServiceProvider provider = Host();

		ConnectionTestResult result = await TestAsync(provider).ConfigureAwait(true);

		Assert.True(result.Succeeded);
		Assert.Equal(ConnectionFailureReason.None, result.Reason);
	}

	// The certificate of the container is self-signed. The steps connect with their own connect function, which takes no such certificate
	[Theory]
	[InlineData("Implicit", true)]
	[InlineData("StartTls", false)]
	public async Task Searching_AServerWithACertificateThatIsNotTrusted_Fails(string mode, bool tlsPort)
	{
		Dictionary<string, string?> settings =
			MailboxHost.Connection("box", greenMail.RequirePort(tlsPort), GreenMailFixture.USER, GreenMailFixture.PASSWORD);
		settings["Connections:box:Tls"] = mode;
		using ServiceProvider provider = MailboxHost.Services(settings, plain: false).BuildServiceProvider();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains("certificate", exception.Message, StringComparison.Ordinal);
		Assert.Equal(ConnectionFailureReason.RequestRefused, (await TestAsync(provider).ConfigureAwait(true)).Reason);
	}

	private static MimeMessage Message(string from, string to, string subject, string text)
	{
		MimeMessage message = new();
		message.From.Add(new MailboxAddress(string.Empty, from));
		message.To.Add(new MailboxAddress(string.Empty, to));
		message.Subject = subject;
		message.Body = new TextPart("plain") { Text = text };
		return message;
	}

	private static async Task<ConnectionTestResult> TestAsync(ServiceProvider provider)
	{
		IConnectionSource source = provider.GetRequiredService<IConnectionSource>();
		ConnectionDefinition connection = await source.GetForStepAsync("box", "Connections/Test", Token).ConfigureAwait(false);
		IConnectionTester tester = Assert.Single(provider.GetServices<IConnectionTester>(), static candidate => candidate.Type == "imap");
		return await tester.TestAsync(connection, Token).ConfigureAwait(false);
	}

	private ServiceProvider Host(Action<MailKitMailboxOptions>? options = null)
		=> MailboxHost
			.Services(MailboxHost.Connection("box", greenMail.RequirePort(), GreenMailFixture.USER, GreenMailFixture.PASSWORD), options)
			.BuildServiceProvider();
}
