// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Which attachment of which message to write to which file.</summary>
/// <param name="Connection">The name of a connection of type <c>imap</c>.</param>
/// <param name="Uid">The UID of the message in the folder.</param>
/// <param name="UidValidity">The UID validity the folder had when <paramref name="Uid"/> was found, as a search returns it.</param>
/// <param name="Attachment">The position of the attachment in <see cref="MailboxMessageV1.Attachments"/>, from 0.</param>
/// <param name="LocalPath">
/// The absolute path of the file to write, below one of <see cref="MailKitMailboxOptions.AllowedRoots"/>, in a folder that exists. The workflow
/// chooses it: the name the sender gave the attachment can hold anything, so do not build the path from it unchecked.
/// </param>
/// <param name="Folder">The folder that holds the message.</param>
/// <param name="Overwrite">Whether a file that is there with other content is replaced.</param>
public record MailboxSaveAttachmentRequestV1(
	[ConnectionName("imap")] string Connection,
	uint Uid,
	uint UidValidity,
	int Attachment,
	string LocalPath,
	string Folder = "INBOX",
	bool Overwrite = false
	) : BaseInput;
