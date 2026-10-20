// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Mail.Internal;

namespace GoldBull.DTFx.Activities.Mail;

/// <summary>
/// Tests of <see cref="SmtpEmailActivities.CreateMailMessage(EmailNotificationDataV1)"/>: how a notification becomes the message handed to the SMTP client. Building the message touches no network.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MailMessageBuildingTests
{
	private static string[] AddressesOf(MailAddressCollection addresses)
		=> [.. addresses.Select(static address => address.Address)];

	/// <summary>
	/// Verifies that every member of a fully populated notification reaches the message.
	/// </summary>
	[Fact]
	public void CreateMailMessage_WithEveryMemberSet_CopiesThemToTheMessage()
	{
		// Arrange
		string[] to = ["ada@example.test", "grace@example.test"];
		string[] cc = ["ops@example.test"];
		string[] replyTo = ["noreply@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Weekly report", "<p>Hello</p>", IsBodyHtml: true, Cc: cc, ReplyTo: replyTo);

		// Act
		using MailMessage message = SmtpEmailActivities.CreateMailMessage(request);

		// Assert
		Assert.NotNull(message.From);
		Assert.Equal("sender@example.test", message.From.Address);
		Assert.Equal("Weekly report", message.Subject);
		Assert.Equal("<p>Hello</p>", message.Body);
		Assert.True(message.IsBodyHtml);
		Assert.Equal(["ada@example.test", "grace@example.test"], AddressesOf(message.To));
		Assert.Equal(["ops@example.test"], AddressesOf(message.CC));
		Assert.Equal(["noreply@example.test"], AddressesOf(message.ReplyToList));
		Assert.Empty(message.Bcc);
	}

	/// <summary>
	/// Verifies that a notification with only its required members produces a plain-text message without copies or reply-to addresses.
	/// </summary>
	[Fact]
	public void CreateMailMessage_WithOnlyTheRequiredMembers_BuildsAPlainTextMessage()
	{
		// Arrange
		string[] to = ["ada@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Hello");

		// Act
		using MailMessage message = SmtpEmailActivities.CreateMailMessage(request);

		// Assert
		Assert.Equal(string.Empty, message.Body);
		Assert.False(message.IsBodyHtml);
		Assert.Empty(message.CC);
		Assert.Empty(message.ReplyToList);
	}

	/// <summary>
	/// Verifies that empty copy and reply-to lists add nothing.
	/// </summary>
	[Fact]
	public void CreateMailMessage_WithEmptyCopyAndReplyToLists_AddsNoAddresses()
	{
		// Arrange
		string[] to = ["ada@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Hello", Cc: [], ReplyTo: []);

		// Act
		using MailMessage message = SmtpEmailActivities.CreateMailMessage(request);

		// Assert
		Assert.Empty(message.CC);
		Assert.Empty(message.ReplyToList);
	}

	/// <summary>
	/// Verifies that the recipients are added as given, a repeated address included.
	/// </summary>
	[Fact]
	public void CreateMailMessage_WithARepeatedRecipient_KeepsEveryOccurrence()
	{
		// Arrange
		string[] to = ["ada@example.test", "ada@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Hello");

		// Act
		using MailMessage message = SmtpEmailActivities.CreateMailMessage(request);

		// Assert
		Assert.Equal(["ada@example.test", "ada@example.test"], AddressesOf(message.To));
	}

	/// <summary>
	/// Verifies that a copy address repeated in another letter case is added once, with the spelling of its first occurrence.
	/// </summary>
	[Fact]
	public void CreateMailMessage_WithRepeatedCopyAddresses_AddsEachOnceIgnoringCase()
	{
		// Arrange
		string[] to = ["ada@example.test"];
		string[] cc = ["Ops@Example.test", "audit@example.test", "ops@example.test", "AUDIT@EXAMPLE.TEST"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Hello", Cc: cc);

		// Act
		using MailMessage message = SmtpEmailActivities.CreateMailMessage(request);

		// Assert
		Assert.Equal(["Ops@Example.test", "audit@example.test"], AddressesOf(message.CC));
	}

	/// <summary>
	/// Verifies that a reply-to address repeated in another letter case is added once, with the spelling of its first occurrence.
	/// </summary>
	[Fact]
	public void CreateMailMessage_WithRepeatedReplyToAddresses_AddsEachOnceIgnoringCase()
	{
		// Arrange
		string[] to = ["ada@example.test"];
		string[] replyTo = ["Help@Example.test", "help@example.test", "billing@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Hello", ReplyTo: replyTo);

		// Act
		using MailMessage message = SmtpEmailActivities.CreateMailMessage(request);

		// Assert
		Assert.Equal(["Help@Example.test", "billing@example.test"], AddressesOf(message.ReplyToList));
	}

	/// <summary>
	/// Verifies that an address with a display name keeps both parts.
	/// </summary>
	[Fact]
	public void CreateMailMessage_WithDisplayNames_KeepsTheNameAndTheAddress()
	{
		// Arrange
		string[] to = ["Ada Lovelace <ada@example.test>"];
		EmailNotificationDataV1 request = new("Sender Team <sender@example.test>", to, "Hello");

		// Act
		using MailMessage message = SmtpEmailActivities.CreateMailMessage(request);

		// Assert
		Assert.NotNull(message.From);
		Assert.Equal("Sender Team", message.From.DisplayName);
		Assert.Equal("sender@example.test", message.From.Address);
		MailAddress recipient = Assert.Single(message.To);
		Assert.Equal("Ada Lovelace", recipient.DisplayName);
		Assert.Equal("ada@example.test", recipient.Address);
	}

	/// <summary>
	/// Verifies that an address that is not an email address is rejected, whichever member holds it.
	/// </summary>
	/// <param name="sender">The sender address.</param>
	/// <param name="recipient">The recipient address.</param>
	/// <param name="copy">The copy address.</param>
	/// <param name="replyTo">The reply-to address.</param>
	[Theory]
	[InlineData("not an address", "ada@example.test", "ops@example.test", "help@example.test")]
	[InlineData("sender@example.test", "not an address", "ops@example.test", "help@example.test")]
	[InlineData("sender@example.test", "ada@example.test", "not an address", "help@example.test")]
	[InlineData("sender@example.test", "ada@example.test", "ops@example.test", "not an address")]
	public void CreateMailMessage_WithAnInvalidAddress_ThrowsFormatException(string sender, string recipient, string copy, string replyTo)
	{
		// Arrange
		string[] to = [recipient];
		string[] cc = [copy];
		string[] replyToList = [replyTo];
		EmailNotificationDataV1 request = new(sender, to, "Hello", Cc: cc, ReplyTo: replyToList);

		// Act and Assert
		Assert.Throws<FormatException>(() => SmtpEmailActivities.CreateMailMessage(request));
	}
}
