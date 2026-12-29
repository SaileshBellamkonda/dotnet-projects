// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Which message to move where.</summary>
/// <param name="Connection">The name of a connection of type <c>imap</c>.</param>
/// <param name="Uid">The UID of the message in the folder.</param>
/// <param name="UidValidity">The UID validity the folder had when <paramref name="Uid"/> was found, as a search returns it.</param>
/// <param name="Destination">The folder the message goes to. It has to exist.</param>
/// <param name="Folder">The folder that holds the message.</param>
public record MailboxMoveRequestV1(
	[ConnectionName("imap")] string Connection,
	uint Uid,
	uint UidValidity,
	string Destination,
	string Folder = "INBOX"
	) : BaseInput;
