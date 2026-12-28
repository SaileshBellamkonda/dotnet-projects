// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Defines the steps that find, read and move the messages of a mailbox over IMAP, and save their attachments.</summary>
/// <remarks>
/// <para>
/// A step takes the name of a connection of type <c>imap</c>, which holds the server and the sign-in: <c>Host</c>, <c>Port</c> (993, or 143 with
/// <c>StartTls</c>), <c>Tls</c> (<c>Implicit</c>, the default, or <c>StartTls</c>), <c>Auth:UserName</c>, and either <c>Auth:Password</c> or
/// <c>Auth:Kind</c> <c>OAuth2</c> with the settings of that kind. The connection is always encrypted and the certificate of the server has to be trusted.
/// </para>
/// <para>
/// Only <c>Email/Move</c> changes the mailbox; the other steps open the folder read-only. What a message holds was written by its sender: treat every
/// value as untrusted input.
/// </para>
/// </remarks>
public interface IMailboxSteps
{
	/// <summary>Finds the messages of a folder that match every criterion of the request.</summary>
	/// <param name="request">The connection, the folder and the criteria.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A token combined with <see cref="MailKitMailboxOptions.Timeout"/>, so either one ends the search.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the UIDs of the matching messages, the newest first.</returns>
	/// <exception cref="StepFailureException">
	/// A value of <paramref name="request"/> cannot be used, the connection cannot be used, the server cannot be reached, refuses the sign-in or the
	/// search, or sends more than the step reads.
	/// </exception>
	[Step(Name = "Email/Search", Version = "V1", Label = "Search a mailbox",
		Description = "Returns the UIDs of the messages of an IMAP folder that match the criteria, the newest first.", ConnectionsMarked = true)]
	Task<MailboxSearchResultV1> SearchV1Async(MailboxSearchRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads one message of a folder.</summary>
	/// <param name="request">The connection, the folder and the message.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A token combined with <see cref="MailKitMailboxOptions.Timeout"/>, so either one ends the read.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the addresses, the subject, the body and the attachment names of the message.</returns>
	/// <exception cref="StepFailureException">
	/// A value of <paramref name="request"/> cannot be used, the UID validity of the folder is not the one of the request, the folder has no message
	/// with the UID, the connection cannot be used, the server cannot be reached, refuses the sign-in or a command, or sends more than the step reads.
	/// </exception>
	[Step(Name = "Email/Read", Version = "V1", Label = "Read a message",
		Description = "Returns the addresses, the subject, the text and the attachment names of one message of an IMAP folder.", ConnectionsMarked = true)]
	Task<MailboxMessageV1> ReadV1Async(MailboxReadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Writes one attachment of a message to a file below <see cref="MailKitMailboxOptions.AllowedRoots"/>.</summary>
	/// <param name="request">The connection, the message, the attachment and the file.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A token combined with <see cref="MailKitMailboxOptions.Timeout"/>, so either one ends the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the file that was written, its size and its SHA-256.</returns>
	/// <exception cref="StepFailureException">
	/// The local path is refused (before any connection) or has another file that may not be replaced, the message is larger than
	/// <see cref="MailKitMailboxOptions.MaxMessageBytes"/> or has no such attachment, or for one of the reasons of <see cref="ReadV1Async"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The file is written whole or not at all, and a replaced file keeps its permissions. The file name the sender gave plays no part in where the file
	/// goes. A step that runs again and finds the file with the same content succeeds, also without <see cref="MailboxSaveAttachmentRequestV1.Overwrite"/>.
	/// </para>
	/// </remarks>
	[Step(Name = "Email/SaveAttachment", Version = "V1", Label = "Save an attachment",
		Description = "Writes one attachment of a message of an IMAP folder to a file below the allowed folders.", ConnectionsMarked = true)]
	Task<MailboxSaveAttachmentResultV1> SaveAttachmentV1Async(
		MailboxSaveAttachmentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Moves one message to another folder of the mailbox.</summary>
	/// <param name="request">The connection, the message and the folder it goes to.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A token combined with <see cref="MailKitMailboxOptions.Timeout"/>, so either one ends the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the UID in the destination, or that the message had left the folder already.</returns>
	/// <exception cref="StepFailureException">
	/// A value of <paramref name="request"/> cannot be used, the UID validity of the folder is not the one of the request, a folder does not exist, the
	/// server offers neither <c>MOVE</c> nor <c>UIDPLUS</c>, or it cannot be reached or refuses the sign-in or a command.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The step is safe to run again: when the folder, with the same UID validity, no longer holds the UID, it succeeds with
	/// <see cref="MailboxMoveResultV1.AlreadyDone"/>, also when the message was deleted or moved by somebody else.
	/// </para>
	/// <para>
	/// A server with <c>MOVE</c> moves the message in one command. Without it, a server with <c>UIDPLUS</c> is told to copy the message, mark it as
	/// deleted and expunge that UID only; a step that fails between these leaves the message in both folders, and running it again can leave two copies
	/// in the destination, never none. A server with neither is refused before anything changes, because it can only expunge every deleted message of the
	/// folder.
	/// </para>
	/// </remarks>
	[Step(Name = "Email/Move", Version = "V1", Label = "Move a message",
		Description = "Moves one message of an IMAP folder to another folder. Running it again succeeds.", ConnectionsMarked = true)]
	Task<MailboxMoveResultV1> MoveV1Async(MailboxMoveRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
