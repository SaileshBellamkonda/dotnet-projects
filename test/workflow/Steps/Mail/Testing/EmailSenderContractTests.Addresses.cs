// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

// The address parser of .NET makes a display name of what it does not use: "a@x.com b@x.com" is the name "a@x.com" of b@x.com.
// Version 2 refuses such an entry, so that no address is dropped without a word. Version 1 sends as it always did.
public abstract partial class EmailSenderContractTests
{
	[Theory]
	[InlineData("one@example.com two@example.com")]
	[InlineData("one@example.com\ttwo@example.com")]
	[InlineData("first last@example.com")]
	[InlineData("Jane Doe one@example.com")]
	[InlineData("one@example.com <two@example.com>")]
	[InlineData("<one@example.com> <two@example.com>")]
	[InlineData("<one@example.com> two@example.com")]
	[InlineData("one@example.com; two@example.com")]
	[InlineData("two@example.com (one@example.com)")]
	[InlineData("(one@example.com) two@example.com")]
	[InlineData("Jane one@work <two@example.com>")]
	[InlineData("one@example.com, two@example.com three@example.com")]
	[InlineData("one@example.com,")]
	[InlineData("first last@example.com, two@example.com")]
	[InlineData("")]
	[InlineData(null)]
	public async Task SendEmailV2Async_WithAnEntryThatWouldBeReadInPart_SendsNothing(string? entry)
	{
		await AssertRefused(RequestV2() with { To = ["fine@example.com", entry!] }).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("From")]
	[InlineData("Cc")]
	[InlineData("Bcc")]
	[InlineData("ReplyTo")]
	public async Task SendEmailV2Async_WithSuchAnEntryInAnyMember_SendsNothing(string member)
	{
		const string Entry = "one@example.com two@example.com";
		EmailNotificationDataV2 request = member switch
		{
			"From" => RequestV2() with { From = Entry },
			"Cc" => RequestV2() with { Cc = [Entry] },
			"Bcc" => RequestV2() with { Bcc = [Entry] },
			_ => RequestV2() with { ReplyTo = [Entry] },
		};

		await AssertRefused(request).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("one@example.com, two@example.com")]
	[InlineData("Jane <one@example.com>, two@example.com")]
	public async Task SendEmailV2Async_WithMoreThanOneMailboxAsTheSender_SendsNothing(string from)
	{
		await AssertRefused(RequestV2() with { From = from }).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("one@example.com")]
	[InlineData("  one@example.com  ")]
	[InlineData("<one@example.com>")]
	[InlineData("Jane <one@example.com>")]
	[InlineData("Dr. Jane O'Neil <one@example.com>")]
	[InlineData("J\u00f6rg <one@example.com>")]
	[InlineData("\"Doe, Jane\" <one@example.com>")]
	[InlineData("\"jane@work <old>\" <one@example.com>")]
	[InlineData("\"a \\\"quoted\\\" name\" <one@example.com>")]
	[InlineData("Jane (work) <one@example.com>")]
	[InlineData("one@example.com (Jane)")]
	public async Task SendEmailV2Async_WithOneMailboxInAnOrdinaryForm_DeliversToIt(string entry)
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Send(provider, RequestV2() with { From = entry, To = [entry] }).ConfigureAwait(true);

		Assert.Equal(["one@example.com"], Assert.Single(server.Messages).Recipients);
	}

	[Theory]
	[InlineData("one@example.com,two@example.com")]
	[InlineData("\"Doe, Jane\" <one@example.com>, Jane <two@example.com>")]
	public async Task SendEmailV2Async_WithAListInOneEntryOfAnyRecipientMember_DeliversToAll(string entry)
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Send(provider, RequestV2() with { To = [], Bcc = [entry], ReplyTo = [entry] }).ConfigureAwait(true);

		Assert.Equal(["one@example.com", "two@example.com"], Sorted(Assert.Single(server.Messages).Recipients));
	}

	[Fact]
	public async Task SendEmailV1Async_WithTwoAddressesAndNoCommaInAnEntry_SendsToTheSecondAsBefore()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Steps(provider).SendEmailV1Async(Request() with { To = ["one@example.com two@example.com"] }, cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(["two@example.com"], Assert.Single(server.Messages).Recipients);
	}

	[Fact]
	public async Task SendEmailV1Async_WithAListAsTheSender_SendsFromItsLastAddressAsBefore()
	{
		SmtpTestServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = Provider(server);

		await Steps(provider).SendEmailV1Async(Request() with { From = "one@example.com, two@example.com" }, cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal("two@example.com", Assert.Single(server.Messages).Sender);
	}
}
