// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>
/// Version 2 of the send step: blind copies, attachments and the message identifier. A refused message never reaches the
/// server, so those cases count the connections.
/// </summary>
public abstract partial class EmailSenderContractTests
{
	[Fact]
	public async Task SendEmailV2Async_WithTheFieldsOfVersion1_DeliversThem()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);
		EmailNotificationDataV2 request = new("sender@example.com", ["one@example.com", "ONE@example.com"], "A subject", "<p>Hello</p>", IsBodyHtml: true,
			Cc: ["copy@example.com", "Copy@example.com"], ReplyTo: ["reply@example.com", "REPLY@example.com"]);

		await Send(provider, request).ConfigureAwait(true);

		SmtpTestMessage message = Assert.Single(server.Messages);
		Assert.Equal("sender@example.com", message.Sender);
		Assert.Equal(["one@example.com", "copy@example.com"], message.Recipients);
		MimeTestPart content = message.Content;
		Assert.Equal("copy@example.com", content.Header("Cc"));
		Assert.Equal("reply@example.com", content.Header("Reply-To"));
		Assert.Equal("A subject", content.Header("Subject"));
		Assert.Equal("text/html", content.TextBody.MediaType);
		Assert.Equal("<p>Hello</p>", content.TextBody.Text);
		Assert.Empty(content.Attachments);
	}

	// RFC 5322, section 3.6.3: the Bcc addresses get the message, and the message does not name them.
	[Fact]
	public async Task SendEmailV2Async_WithBlindCopies_DeliversToThemWithoutNamingThem()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Send(provider, RequestV2() with { Bcc = ["hidden@example.com", "Hidden@example.com"] }).ConfigureAwait(true);

		SmtpTestMessage message = Assert.Single(server.Messages);
		Assert.Equal(["one@example.com", "hidden@example.com"], message.Recipients);
		Assert.Null(message.Content.Header("Bcc"));
		Assert.DoesNotContain("hidden@example.com", message.Raw, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public async Task SendEmailV2Async_WithOnlyBlindCopies_Delivers()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Send(provider, RequestV2() with { To = [], Bcc = ["hidden@example.com"] }).ConfigureAwait(true);

		Assert.Equal(["hidden@example.com"], Assert.Single(server.Messages).Recipients);
	}

	[Fact]
	public async Task SendEmailV2Async_WithoutARecipient_FailsBeforeAnyConnection()
		=> await AssertRefused(RequestV2() with { To = [] }).ConfigureAwait(true);

	// RFC 5322, section 3.6.4: the header value is the identifier between angle brackets.
	[Theory]
	[InlineData("<order-42@example.com>")]
	[InlineData("order-42@example.com")]
	public async Task SendEmailV2Async_WithAMessageId_SendsAndReturnsIt(string messageId)
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		EmailNotificationResultV2 result = await Send(provider, RequestV2() with { MessageId = messageId }).ConfigureAwait(true);

		Assert.Equal("<order-42@example.com>", result.MessageId);
		Assert.Equal("<order-42@example.com>", Assert.Single(server.Messages).Content.Header("Message-ID"));
	}

	[Fact]
	public async Task SendEmailV2Async_WithoutAMessageId_MakesOneForEachSendAndReturnsIt()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		EmailNotificationResultV2 first = await Send(provider, RequestV2()).ConfigureAwait(true);
		EmailNotificationResultV2 second = await Send(provider, RequestV2()).ConfigureAwait(true);

		Assert.Matches("^<[^<>@\\s]+@[^<>@\\s]+>$", first.MessageId);
		Assert.NotEqual(first.MessageId, second.MessageId);
		Assert.Equal([first.MessageId, second.MessageId], server.Messages.Select(static message => message.Content.Header("Message-ID")));
	}

	[Fact]
	public async Task SendEmailV2Async_WithAnAttachmentAsBase64_DeliversItsNameTypeAndBytes()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);
		byte[] content = [.. Enumerable.Range(0, 256).Select(static value => (byte)value)];

		await Send(provider, With(new EmailAttachmentV1("report.pdf", "application/pdf", Convert.ToBase64String(content)))).ConfigureAwait(true);

		MimeTestPart message = Assert.Single(server.Messages).Content;
		Assert.Equal("multipart/mixed", message.MediaType);
		Assert.Equal("Body", message.TextBody.Text);
		MimeTestPart attachment = Assert.Single(message.Attachments);
		Assert.Equal("report.pdf", attachment.AttachmentName);
		Assert.Equal("application/pdf", attachment.MediaType);
		Assert.Equal(content, attachment.Decode());
	}

	[Fact]
	public async Task SendEmailV2Async_WithAttachmentsFromFiles_DeliversTheContentOfTheFiles()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using AttachmentFolder folder = new();
		using ServiceProvider provider = Provider(server, settings => settings.AllowedRoots.Add(folder.Allowed));
		string first = folder.Inside("first.txt", [1, 2, 3]);
		string second = folder.Inside("stored.bin", [4, 5]);

		await Send(provider, With(new EmailAttachmentV1(LocalPath: first), new EmailAttachmentV1("shown.bin", LocalPath: second))).ConfigureAwait(true);

		MimeTestPart[] attachments = Assert.Single(server.Messages).Content.Attachments;
		Assert.Equal(["first.txt", "shown.bin"], attachments.Select(static part => part.AttachmentName));
		Assert.All(attachments, static part => Assert.Equal("application/octet-stream", part.MediaType));
		Assert.Equal([1, 2, 3], attachments[0].Decode());
		Assert.Equal([4, 5], attachments[1].Decode());
	}

	[Theory]
	[InlineData("report.txt", null, null)]
	[InlineData("report.txt", "AQID", "a-file")]
	[InlineData("report.txt", "not base64!", null)]
	[InlineData(null, "AQID", null)]
	public async Task SendEmailV2Async_WithAnAttachmentThatCannotBeUsed_FailsBeforeAnyConnection(string? fileName, string? contentBase64, string? file)
	{
		using AttachmentFolder folder = new();
		string? path = file is null ? null : folder.Inside(file, [1]);

		await AssertRefused(With(new EmailAttachmentV1(fileName, ContentBase64: contentBase64, LocalPath: path)),
			settings => settings.AllowedRoots.Add(folder.Allowed)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("outside the root")]
	[InlineData("through the parent of the root")]
	[InlineData("relative")]
	[InlineData("missing")]
	[InlineData("a folder")]
	public async Task SendEmailV2Async_WithAnAttachmentPathThatIsRefused_FailsBeforeAnyConnection(string kind)
	{
		using AttachmentFolder folder = new();
		string outside = folder.Outside("private.txt", [1]);
		string path = kind switch
		{
			"outside the root" => outside,
			"through the parent of the root" => Path.Combine(folder.Allowed, "..", "private.txt"),
			"relative" => "private.txt",
			"missing" => Path.Combine(folder.Allowed, "missing.txt"),
			_ => folder.Allowed,
		};

		await AssertRefused(With(new EmailAttachmentV1(LocalPath: path)), settings => settings.AllowedRoots.Add(folder.Allowed)).ConfigureAwait(true);
	}

	[Fact]
	public async Task SendEmailV2Async_WithAnAttachmentPathAndNoAllowedRoot_FailsBeforeAnyConnection()
	{
		using AttachmentFolder folder = new();

		await AssertRefused(With(new EmailAttachmentV1(LocalPath: folder.Inside("first.txt", [1])))).ConfigureAwait(true);
	}

	[Fact]
	public async Task SendEmailV2Async_WithALinkThatLeavesTheAllowedRoot_FailsBeforeAnyConnection()
	{
		using AttachmentFolder folder = new();
		string link = Path.Combine(folder.Allowed, "link.txt");
		try
		{
			_ = File.CreateSymbolicLink(link, folder.Outside("private.txt", [1]));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This environment does not permit creating symbolic links.");
		}

		await AssertRefused(With(new EmailAttachmentV1(LocalPath: link)), settings => settings.AllowedRoots.Add(folder.Allowed)).ConfigureAwait(true);
	}

	// The limit is 8 bytes and counts every attachment of the message.
	[Theory]
	[InlineData("content")]
	[InlineData("file")]
	[InlineData("both together")]
	public async Task SendEmailV2Async_WithAttachmentsOverTheSizeLimit_FailsBeforeAnyConnection(string kind)
	{
		using AttachmentFolder folder = new();
		EmailAttachmentV1 content = new("content.bin", ContentBase64: Convert.ToBase64String(new byte[kind == "content" ? 9 : 5]));
		EmailAttachmentV1 file = new(LocalPath: folder.Inside("file.bin", new byte[kind == "file" ? 9 : 4]));
		EmailAttachmentV1[] attachments = kind switch
		{
			"content" => [content],
			"file" => [file],
			_ => [content, file],
		};

		await AssertRefused(With(attachments), settings =>
		{
			settings.AllowedRoots.Add(folder.Allowed);
			settings.MaxAttachmentBytes = 8;
		}).ConfigureAwait(true);
	}

	[Fact]
	public async Task SendEmailV2Async_WithAttachmentsAtTheSizeLimit_Delivers()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server, static settings => settings.MaxAttachmentBytes = 8);

		await Send(provider, With(new EmailAttachmentV1("a.bin", ContentBase64: Convert.ToBase64String(new byte[5])),
			new EmailAttachmentV1("b.bin", ContentBase64: Convert.ToBase64String(new byte[3])))).ConfigureAwait(true);

		Assert.Equal(2, Assert.Single(server.Messages).Content.Attachments.Length);
	}

	[Theory]
	[InlineData("From", "\r\n")]
	[InlineData("To", "\r\n")]
	[InlineData("To", "\n")]
	[InlineData("Cc", "\r\n")]
	[InlineData("Bcc", "\r\n")]
	[InlineData("Bcc", "\n")]
	[InlineData("ReplyTo", "\r\n")]
	[InlineData("Subject", "\r\n")]
	[InlineData("Subject", "\r")]
	[InlineData("Subject", "\n")]
	[InlineData("MessageId", "\r\n")]
	[InlineData("MessageId", "\n")]
	[InlineData("FileName", "\r\n")]
	[InlineData("FileName", "\n")]
	[InlineData("ContentType", "\r\n")]
	public async Task SendEmailV2Async_WithALineBreakInAHeaderValue_FailsBeforeAnyConnection(string field, string lineBreak)
	{
		string injected = $"{lineBreak}Bcc: added@example.com";
		string address = "one@example.com" + injected;
		EmailNotificationDataV2 request = field switch
		{
			"From" => RequestV2() with { From = address },
			"To" => RequestV2() with { To = [address] },
			"Cc" => RequestV2() with { Cc = [address] },
			"Bcc" => RequestV2() with { Bcc = [address] },
			"ReplyTo" => RequestV2() with { ReplyTo = [address] },
			"Subject" => RequestV2() with { Subject = "Subject" + injected },
			"MessageId" => RequestV2() with { MessageId = "<order-42@example.com>" + injected },
			"FileName" => With(new EmailAttachmentV1("report.txt" + injected, ContentBase64: "AQID")),
			_ => With(new EmailAttachmentV1("report.txt", "text/plain" + injected, "AQID")),
		};

		await AssertRefused(request).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendEmailV2Async_WithUseSslAgainstAServerWithoutStartTls_SendsNothing(bool withCredential)
	{
		SmtpTestServer server = new(offerSignIn: true);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server, settings => RequireTls(settings, withCredential));

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => Send(provider, RequestV2())).ConfigureAwait(true);

		Assert.DoesNotContain(PASSWORD, thrown.ToString(), StringComparison.Ordinal);
		AssertNothingSent(server);
	}

	[Fact]
	public async Task SendEmailV2Async_RejectedByTheServer_ThrowsStepFailureException()
	{
		SmtpTestServer server = new(rejectRecipients: true);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Assert.ThrowsAsync<StepFailureException>(() => Send(provider, RequestV2())).ConfigureAwait(true);

		Assert.Empty(server.Messages);
	}

	[Fact]
	public async Task SendEmailV2Async_AgainstASilentServerWithASendTimeout_ThrowsStepFailureException()
	{
		SmtpTestServer server = new(silent: true);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server, static settings => settings.SendTimeout = TimeSpan.FromMilliseconds(50));

		await Assert.ThrowsAsync<StepFailureException>(() => Send(provider, RequestV2())).ConfigureAwait(true);
	}

	[Fact]
	public async Task SendEmailV2Async_CanceledByTheCaller_ThrowsOperationCanceledException()
	{
		SmtpTestServer server = new(silent: true);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);
		using CancellationTokenSource caller = new();

		Task send = Steps(provider).SendEmailV2Async(RequestV2(), cancellationToken: caller.Token);
		await caller.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => send).ConfigureAwait(true);
	}

	private static EmailNotificationDataV2 RequestV2() => new("sender@example.com", ["one@example.com"], "Subject", "Body");

	private static EmailNotificationDataV2 With(params EmailAttachmentV1[] attachments) => RequestV2() with { Attachments = attachments };

	private static Task<EmailNotificationResultV2> Send(ServiceProvider provider, EmailNotificationDataV2 request)
		=> Steps(provider).SendEmailV2Async(request, cancellationToken: Token);

	private async Task AssertRefused(EmailNotificationDataV2 request, Action<SmtpSettings>? configure = null)
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server, configure);

		await Assert.ThrowsAsync<StepFailureException>(() => Send(provider, request)).ConfigureAwait(true);

		Assert.Equal(0, await server.CountConnectionsAsync(Token).ConfigureAwait(true));
	}
}
