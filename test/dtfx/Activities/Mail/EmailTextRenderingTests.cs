// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Mail.Internal;

namespace GoldBull.DTFx.Activities.Mail;

/// <summary>
/// Tests of <see cref="SmtpEmailActivities.EmailDataToTextV1Async(EmailNotificationDataV1)"/>: the plain-text preview of a notification, including the conversion of an HTML body to text.
/// </summary>
/// <remarks>
/// The header lines end with a line feed whatever the platform, and the blank line and the body end with <see cref="Environment.NewLine"/>, so the expected texts are built the same way.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EmailTextRenderingTests : IDisposable
{
	private static readonly string _newLine = Environment.NewLine;

	private readonly TestMeterFactory _meterFactory = new();

	/// <inheritdoc/>
	public void Dispose() => _meterFactory.Dispose();

	private SmtpEmailActivities CreateActivities()
		=> new(new SmtpSettings { Host = "smtp.example.test" }, logger: null, _meterFactory);

	private static EmailNotificationDataV1 CreateNotification(string? body, bool isBodyHtml = false, string[]? cc = null)
	{
		string[] to = ["ada@example.test", "grace@example.test"];
		return new EmailNotificationDataV1("sender@example.test", to, "Weekly report", body, isBodyHtml, cc);
	}

	/// <summary>
	/// Verifies the layout of a plain-text notification: sender, recipients and subject, a blank line, then the body.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_WithAPlainBody_ListsTheHeadersThenTheBody()
	{
		// Arrange
		SmtpEmailActivities activities = CreateActivities();
		EmailNotificationDataV1 notification = CreateNotification("Hello team.");

		// Act
		string text = await activities.EmailDataToTextV1Async(notification);

		// Assert
		Assert.Equal($"From: sender@example.test\nTo: ada@example.test, grace@example.test\nSubject: Weekly report\n{_newLine}Hello team.{_newLine}", text);
	}

	/// <summary>
	/// Verifies that the carbon copy recipients get their own line between the recipients and the subject, joined with a comma, and are listed as given.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_WithCarbonCopyRecipients_AddsACcLineWithoutRemovingDuplicates()
	{
		// Arrange
		SmtpEmailActivities activities = CreateActivities();
		EmailNotificationDataV1 notification = CreateNotification("Hello team.", cc: ["ops@example.test", "OPS@example.test"]);

		// Act
		string text = await activities.EmailDataToTextV1Async(notification);

		// Assert
		Assert.Equal($"From: sender@example.test\nTo: ada@example.test, grace@example.test\nCC: ops@example.test, OPS@example.test\nSubject: Weekly report\n{_newLine}Hello team.{_newLine}", text);
	}

	/// <summary>
	/// Verifies that an empty carbon copy list leaves the line out.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_WithAnEmptyCarbonCopyList_OmitsTheCcLine()
	{
		// Arrange
		SmtpEmailActivities activities = CreateActivities();
		EmailNotificationDataV1 notification = CreateNotification("Hello team.", cc: []);

		// Act
		string text = await activities.EmailDataToTextV1Async(notification);

		// Assert
		Assert.DoesNotContain("CC:", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the reply-to addresses do not appear in the preview.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_WithReplyToAddresses_DoesNotListThem()
	{
		// Arrange
		SmtpEmailActivities activities = CreateActivities();
		string[] replyTo = ["noreply@example.test"];
		EmailNotificationDataV1 notification = CreateNotification("Hello team.") with { ReplyTo = replyTo };

		// Act
		string text = await activities.EmailDataToTextV1Async(notification);

		// Assert
		Assert.DoesNotContain("noreply@example.test", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a notification without a body, or with a body of only white space, ends after the blank line that follows the headers.
	/// </summary>
	/// <param name="body">The body under test.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public async Task EmailDataToTextV1Async_WithoutAUsableBody_EndsAfterTheBlankLine(string? body)
	{
		// Arrange
		SmtpEmailActivities activities = CreateActivities();
		EmailNotificationDataV1 notification = CreateNotification(body);

		// Act
		string text = await activities.EmailDataToTextV1Async(notification);

		// Assert
		Assert.Equal($"From: sender@example.test\nTo: ada@example.test, grace@example.test\nSubject: Weekly report\n{_newLine}", text);
	}

	/// <summary>
	/// Verifies that a body flagged as plain text is copied as it is, even when it looks like HTML.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_WithAPlainBodyThatLooksLikeHtml_CopiesItUnchanged()
	{
		// Arrange
		SmtpEmailActivities activities = CreateActivities();
		EmailNotificationDataV1 notification = CreateNotification("<p>Hello <b>team</b></p>", isBodyHtml: false);

		// Act
		string text = await activities.EmailDataToTextV1Async(notification);

		// Assert
		Assert.EndsWith($"{_newLine}<p>Hello <b>team</b></p>{_newLine}", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an HTML body is converted: the markup is gone and the words are kept.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_WithAnHtmlBody_ConvertsItToPlainText()
	{
		// Arrange
		SmtpEmailActivities activities = CreateActivities();
		EmailNotificationDataV1 notification = CreateNotification("<p>Hello <b>team</b></p>", isBodyHtml: true);

		// Act
		string text = await activities.EmailDataToTextV1Async(notification);

		// Assert
		Assert.EndsWith($"{_newLine}Hello team{_newLine}", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that each paragraph of an HTML body starts on its own line, with no blank line between them.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_WithTwoHtmlParagraphs_PutsEachOnItsOwnLine()
	{
		// Arrange
		SmtpEmailActivities activities = CreateActivities();
		EmailNotificationDataV1 notification = CreateNotification("<p>First paragraph.</p><p>Second paragraph.</p>", isBodyHtml: true);

		// Act
		string text = await activities.EmailDataToTextV1Async(notification);

		// Assert
		Assert.EndsWith($"{_newLine}First paragraph.\nSecond paragraph.{_newLine}", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a horizontal rule becomes a line of ten dashes.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_WithAnHtmlHorizontalRule_RendersTenDashes()
	{
		// Arrange
		SmtpEmailActivities activities = CreateActivities();
		EmailNotificationDataV1 notification = CreateNotification("<p>Above</p><hr><p>Below</p>", isBodyHtml: true);

		// Act
		string text = await activities.EmailDataToTextV1Async(notification);

		// Assert
		Assert.EndsWith($"{_newLine}Above\n----------\nBelow{_newLine}", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an HTML table is rendered as aligned rows of cells, with the header cells in upper case, not as markup.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_WithAnHtmlTable_RendersTheCellsAsRows()
	{
		// Arrange
		SmtpEmailActivities activities = CreateActivities();
		EmailNotificationDataV1 notification = CreateNotification("<table><tr><th>Name</th><th>Count</th></tr><tr><td>Widgets</td><td>3</td></tr></table>", isBodyHtml: true);

		// Act
		string text = await activities.EmailDataToTextV1Async(notification);

		// Assert
		Assert.EndsWith($"{_newLine}NAME      COUNT\nWidgets   3{_newLine}", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a long paragraph is not wrapped: the word wrap limit is far above the length of an ordinary line.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_WithALongHtmlParagraph_KeepsItOnOneLine()
	{
		// Arrange
		SmtpEmailActivities activities = CreateActivities();
		string sentence = string.Join(' ', Enumerable.Repeat("The quick brown fox jumps over the lazy dog.", 10));
		EmailNotificationDataV1 notification = CreateNotification($"<p>{sentence}</p>", isBodyHtml: true);

		// Act
		string text = await activities.EmailDataToTextV1Async(notification);

		// Assert
		Assert.Contains(sentence, text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a conversion that fails still brings the active counter back down.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_WithANullRecipientList_FailsAndBalancesTheActiveCounter()
	{
		// Arrange
		using MeasurementCollector collector = new(_meterFactory);
		SmtpEmailActivities activities = CreateActivities();
		EmailNotificationDataV1 notification = CreateNotification("Hello team.") with { To = null! };

		// Act
		await Assert.ThrowsAsync<ArgumentNullException>(() => activities.EmailDataToTextV1Async(notification));

		// Assert
		long[] upThenDown = [1, -1];
		Assert.Equal(upThenDown, collector.ValuesOf("activity.email_to_text.active"));
	}
}
