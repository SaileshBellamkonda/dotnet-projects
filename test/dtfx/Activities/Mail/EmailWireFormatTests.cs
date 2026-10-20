// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Mail;

/// <summary>
/// Wire-format tests of the email activity DTO: it is serialized with the converter that writes the orchestration history and compared with a committed golden file, so renaming or retyping a property fails a test
/// instead of corrupting the replay of a running orchestration.
/// </summary>
/// <remarks>
/// <para>
/// A changed golden file is a wire-format change and needs a new DTO version (<c>V2</c>), not an edit of the existing one.
/// </para>
/// <para>
/// <see cref="SmtpSettings"/> has no golden file: it is bound from configuration when the worker starts, never serialized into the orchestration history, and it holds the SMTP credential.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EmailWireFormatTests
{
	private static readonly TypelessJsonDataConverter _converter = new();

	private static EmailNotificationDataV1 CreateNotification()
	{
		string[] to = ["ada@example.test", "grace@example.test"];
		string[] cc = ["ops@example.test"];
		string[] replyTo = ["noreply@example.test"];
		EmailNotificationDataV1 notification = new("sender@example.test", to, "Weekly report", "<p>Hello <b>team</b></p>", IsBodyHtml: true, Cc: cc, ReplyTo: replyTo);
		notification.AdditionalData["tenant"] = "contoso";
		return notification;
	}

	/// <summary>
	/// Verifies the stored JSON of a fully populated notification.
	/// </summary>
	[Fact]
	public void EmailNotificationDataV1_Serialized_MatchesTheGoldenFile()
	{
		// Arrange
		EmailNotificationDataV1 notification = CreateNotification();

		// Act and Assert
		WireGolden.AssertMatches(notification, nameof(EmailNotificationDataV1));
	}

	/// <summary>
	/// Verifies that a notification stored by an earlier release is read back into the same values.
	/// </summary>
	[Fact]
	public void EmailNotificationDataV1_ReadFromTheGoldenFile_RestoresEveryValue()
	{
		// Act
		EmailNotificationDataV1 notification = WireGolden.ReadGolden<EmailNotificationDataV1>(nameof(EmailNotificationDataV1));

		// Assert
		Assert.Equal("sender@example.test", notification.From);
		Assert.Equal(["ada@example.test", "grace@example.test"], notification.To);
		Assert.Equal("Weekly report", notification.Subject);
		Assert.Equal("<p>Hello <b>team</b></p>", notification.Body);
		Assert.True(notification.IsBodyHtml);
		Assert.NotNull(notification.Cc);
		Assert.Equal(["ops@example.test"], notification.Cc);
		Assert.NotNull(notification.ReplyTo);
		Assert.Equal(["noreply@example.test"], notification.ReplyTo);
		Assert.Equal("contoso", notification.AdditionalData["tenant"]);
	}

	/// <summary>
	/// Verifies that a notification stored with only its required members, as an older release may have written it, still reads back with the other members at their defaults.
	/// </summary>
	[Fact]
	public void EmailNotificationDataV1_ReadFromARequiredMembersOnlyEntry_DefaultsTheOtherMembers()
	{
		// Act
		EmailNotificationDataV1 notification = _converter.Deserialize<EmailNotificationDataV1>("""{"from":"sender@example.test","to":["ada@example.test"],"subject":"Hello"}""");

		// Assert
		Assert.Equal("sender@example.test", notification.From);
		Assert.Equal(["ada@example.test"], notification.To);
		Assert.Equal("Hello", notification.Subject);
		Assert.Null(notification.Body);
		Assert.False(notification.IsBodyHtml);
		Assert.Null(notification.Cc);
		Assert.Null(notification.ReplyTo);
		Assert.Empty(notification.AdditionalData);
	}

	/// <summary>
	/// Verifies that the stored property names are the camel-cased member names, which the history of running orchestrations contains.
	/// </summary>
	[Fact]
	public void EmailNotificationDataV1_Serialized_UsesTheStoredPropertyNames()
	{
		// Arrange
		EmailNotificationDataV1 notification = CreateNotification();

		// Act
		JObject json = JObject.Parse(WireGolden.Serialize(notification));

		// Assert
		string[] names = [.. json.Properties().Select(static property => property.Name).Order(StringComparer.Ordinal)];
		Assert.Equal(["additionalData", "body", "cc", "from", "isBodyHtml", "replyTo", "subject", "to"], names);
	}
}
