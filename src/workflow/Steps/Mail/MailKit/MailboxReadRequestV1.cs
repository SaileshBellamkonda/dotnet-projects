// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Which message of a mailbox to read.</summary>
/// <param name="Connection">The name of a connection of type <c>imap</c>.</param>
/// <param name="Uid">The UID of the message in the folder.</param>
/// <param name="UidValidity">The UID validity the folder had when <paramref name="Uid"/> was found, as a search returns it.</param>
/// <param name="Folder">The folder that holds the message.</param>
/// <param name="MaxBodyCharacters">
/// The most characters of the body to return, or <see langword="null"/> for <see cref="MailKitMailboxOptions.MaxBodyCharacters"/>, which a larger value
/// does not raise.
/// </param>
public record MailboxReadRequestV1(
	[ConnectionName("imap")] string Connection,
	uint Uid,
	uint UidValidity,
	string Folder = "INBOX",
	int? MaxBodyCharacters = null
	) : BaseInput;
