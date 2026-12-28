// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>What a sender keeps out of failures and logs, what it refuses, and what it does with hostile input.</summary>
public abstract partial class EmailSenderContractTests
{
	[Theory]
	[InlineData("files")]
	[InlineData("")]
	public void Starting_WithAnAllowedRootThatIsNotAbsolute_IsRefused(string root)
	{
		using ServiceProvider provider = Provider(port: 25, settings => settings.AllowedRoots.Add(root));

		OptionsValidationException thrown = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains(nameof(SmtpSettings.AllowedRoots), thrown.Message, StringComparison.Ordinal);
		Assert.Throws<OptionsValidationException>(() => Steps(provider));
	}

	// RFC 4954 sends the credential in Base64: alone with LOGIN, and behind the user name with PLAIN. A server that repeats
	// what it was sent must not get it into the failure or the log, with either version of the step.
	[Theory]
	[InlineData("as it is")]
	[InlineData("Base64")]
	[InlineData("PLAIN response")]
	public async Task SendEmailV1Async_WhenTheServerRepeatsThePassword_KeepsItOutOfTheFailureAndTheLog(string form)
		=> await AssertPasswordKeptOut(form, provider => Steps(provider).SendEmailV1Async(Request(), cancellationToken: Token)).ConfigureAwait(true);

	[Theory]
	[InlineData("as it is")]
	[InlineData("Base64")]
	[InlineData("PLAIN response")]
	public async Task SendEmailV2Async_WhenTheServerRepeatsThePassword_KeepsItOutOfTheFailureAndTheLog(string form)
		=> await AssertPasswordKeptOut(form, provider => Send(provider, RequestV2())).ConfigureAwait(true);

	[Theory]
	[InlineData("outside the root")]
	[InlineData("missing")]
	[InlineData("a folder")]
	[InlineData("relative")]
	public async Task SendEmailV2Async_WithAnAttachmentPathThatIsRefused_KeepsThePathOutOfTheFailureAndTheLog(string kind)
	{
		using AttachmentFolder folder = new();
		string path = kind switch
		{
			"outside the root" => folder.Outside("unmentioned.txt", [1]),
			"missing" => Path.Combine(folder.Allowed, "unmentioned.txt"),
			"a folder" => Directory.CreateDirectory(Path.Combine(folder.Allowed, "unmentioned.txt")).FullName,
			_ => "unmentioned.txt",
		};

		(string failure, string log) = await Refused(With(new EmailAttachmentV1(LocalPath: path)), settings => settings.AllowedRoots.Add(folder.Allowed))
			.ConfigureAwait(true);

		Assert.DoesNotContain("unmentioned", failure, StringComparison.Ordinal);
		Assert.DoesNotContain("unmentioned", log, StringComparison.Ordinal);
		Assert.NotEmpty(log);
	}

	[Theory]
	[InlineData("not Base64")]
	[InlineData("too large")]
	[InlineData("no media type")]
	public async Task SendEmailV2Async_WithAnAttachmentContentThatIsRefused_KeepsItOutOfTheFailureAndTheLog(string kind)
	{
		string content = kind == "not Base64" ? "unmentioned!content" : Convert.ToBase64String("unmentioned content"u8);
		EmailAttachmentV1 attachment = new("report.txt", kind == "no media type" ? "text" : null, content);

		(string failure, string log) = await Refused(With(attachment), settings => settings.MaxAttachmentBytes = kind == "too large" ? 8 : 1024)
			.ConfigureAwait(true);

		Assert.DoesNotContain(content, failure, StringComparison.Ordinal);
		Assert.DoesNotContain(content, log, StringComparison.Ordinal);
		Assert.DoesNotContain("unmentioned content", failure, StringComparison.Ordinal);
		Assert.NotEmpty(log);
	}

	// The size is known from the length of the text, so a content of 16 MiB over a limit of 8 bytes is refused before the
	// bytes are made. The refusal runs on the calling thread, which makes its allocations countable.
	[Fact]
	public async Task SendEmailV2Async_WithContentFarOverTheSizeLimit_IsRefusedWithoutDecodingIt()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server, static settings => settings.MaxAttachmentBytes = 8);
		IEmailSteps steps = Steps(provider);
		// A first refusal, so that what is allocated once per process is not counted.
		EmailNotificationDataV2 small = With(new EmailAttachmentV1("a.bin", ContentBase64: Convert.ToBase64String(new byte[9])));
		await Assert.ThrowsAsync<StepFailureException>(() => steps.SendEmailV2Async(small, cancellationToken: Token)).ConfigureAwait(true);
		EmailNotificationDataV2 large = With(new EmailAttachmentV1("a.bin", ContentBase64: new string('A', 22_369_624)));

		long before = GC.GetAllocatedBytesForCurrentThread();
		Task send = steps.SendEmailV2Async(large, cancellationToken: Token);
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		await Assert.ThrowsAsync<StepFailureException>(() => send).ConfigureAwait(true);
		Assert.InRange(allocated, 0, 1_048_576);
	}

	// A device reports a length of zero and never ends: reading has to stop by what arrives.
	[Fact]
	public async Task SendEmailV2Async_WithAFileThatNeverEnds_StopsAtTheSizeLimit()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs /dev/zero.");

		await AssertRefused(With(new EmailAttachmentV1(LocalPath: "/dev/zero")), static settings =>
		{
			settings.AllowedRoots.Add("/dev");
			settings.MaxAttachmentBytes = 8;
		}).ConfigureAwait(true);
	}

	[Fact]
	public async Task SendEmailV2Async_WithATextAttachment_DeliversItByteForByte()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);
		byte[] content = "one\ntwo\r\n.three = \t\n"u8.ToArray();

		await Send(provider, With(new EmailAttachmentV1("lines.txt", "text/plain", Convert.ToBase64String(content)))).ConfigureAwait(true);

		Assert.Equal(content, Assert.Single(Assert.Single(server.Messages).Content.Attachments).Decode());
	}

	// How a name outside ASCII is encoded differs between mail libraries, so only the delivery is asserted.
	[Fact]
	public async Task SendEmailV2Async_WithAFileNameOutsideAscii_DeliversTheAttachment()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Send(provider, With(new EmailAttachmentV1("r\u00e9sum\u00e9.txt", ContentBase64: "AQID"))).ConfigureAwait(true);

		MimeTestPart attachment = Assert.Single(Assert.Single(server.Messages).Content.Attachments);
		Assert.Equal([1, 2, 3], attachment.Decode());
		Assert.NotEmpty(attachment.AttachmentName!);
	}

	[Theory]
	[InlineData("text")]
	[InlineData("")]
	public async Task SendEmailV2Async_WithAContentTypeThatIsNone_FailsBeforeAnyConnection(string contentType)
		=> await AssertRefused(With(new EmailAttachmentV1("report.txt", contentType, "AQID"))).ConfigureAwait(true);

	// RFC 5322, section 3.6.4: one identifier, "left@right", of printable characters without spaces or angle brackets.
	[Theory]
	[InlineData("order-42")]
	[InlineData("<>")]
	[InlineData("<order 42@example.com>")]
	[InlineData("<a@example.com> <b@example.com>")]
	[InlineData("<a@b@example.com>")]
	[InlineData("<order-42@example.com")]
	[InlineData("@example.com")]
	[InlineData("order-42@")]
	[InlineData("order-\u00e9@example.com")]
	public async Task SendEmailV2Async_WithAMessageIdThatIsNone_FailsBeforeAnyConnection(string messageId)
		=> await AssertRefused(RequestV2() with { MessageId = messageId }).ConfigureAwait(true);

	[Fact]
	public async Task SendEmailV2Async_FromADomainOutsideAscii_MakesAnAsciiMessageId()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		EmailNotificationResultV2 result = await Send(provider, RequestV2() with { From = "sender@b\u00fccher.example" }).ConfigureAwait(true);

		Assert.EndsWith("@xn--bcher-kva.example>", result.MessageId, StringComparison.Ordinal);
	}

	private async Task AssertPasswordKeptOut(string form, Func<ServiceProvider, Task> send)
	{
		string repeated = form switch
		{
			"as it is" => PASSWORD,
			"Base64" => Convert.ToBase64String(Encoding.UTF8.GetBytes(PASSWORD)),
			_ => Convert.ToBase64String(Encoding.UTF8.GetBytes($"\0user\0{PASSWORD}")),
		};
		SmtpTestServer server = new(greeting: $"554 refused {repeated}");
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using RecordingLoggerFactory log = new();
		using ServiceProvider provider = Provider(server.Port, static settings => RequireTls(settings, withCredential: true), log);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => send(provider)).ConfigureAwait(true);

		// The reply is still reported, without the password
		Assert.Contains("refused", thrown.Message, StringComparison.Ordinal);
		Assert.Contains("refused", log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(repeated, thrown.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(repeated, log.Text, StringComparison.Ordinal);
	}

	private async Task<(string Failure, string Log)> Refused(EmailNotificationDataV2 request, Action<SmtpSettings> configure)
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using RecordingLoggerFactory log = new();
		using ServiceProvider provider = Provider(server.Port, configure, log);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => Send(provider, request)).ConfigureAwait(true);

		Assert.Equal(0, await server.CountConnectionsAsync(Token).ConfigureAwait(true));
		return (thrown.ToString(), log.Text);
	}
}
