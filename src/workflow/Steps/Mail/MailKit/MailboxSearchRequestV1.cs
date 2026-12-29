// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>What to search for in one folder of a mailbox. Every criterion that is set has to match.</summary>
/// <param name="Connection">The name of a connection of type <c>imap</c>.</param>
/// <param name="Folder">The folder to search, with the separator of the server between its levels.</param>
/// <param name="From">Text the sender has to hold, or <see langword="null"/> for any sender.</param>
/// <param name="To">Text a recipient in To has to hold, or <see langword="null"/> for any.</param>
/// <param name="Subject">Text the subject has to hold, or <see langword="null"/> for any.</param>
/// <param name="Text">Text the body has to hold, or <see langword="null"/> for any.</param>
/// <param name="Since">The first day the server may have received the message, or <see langword="null"/> for no limit.</param>
/// <param name="Before">The day the server has to have received the message before, or <see langword="null"/> for no limit.</param>
/// <param name="UnseenOnly">Whether to leave out the messages that are marked as seen.</param>
/// <param name="MaxResults">
/// The most UIDs to return, or <see langword="null"/> for <see cref="MailKitMailboxOptions.MaxSearchResults"/>, which a larger value does not raise.
/// </param>
/// <remarks>
/// <para>The server does the matching and ignores letter case. No criterion and no folder name may hold a control character.</para>
/// </remarks>
public record MailboxSearchRequestV1(
	[ConnectionName("imap")] string Connection,
	string Folder = "INBOX",
	string? From = null,
	string? To = null,
	string? Subject = null,
	string? Text = null,
	DateOnly? Since = null,
	DateOnly? Before = null,
	bool UnseenOnly = false,
	int? MaxResults = null
	) : BaseInput;
