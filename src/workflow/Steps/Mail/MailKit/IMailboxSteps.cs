// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Defines the steps that find and read the messages of a mailbox over IMAP.</summary>
/// <remarks>
/// <para>
/// A step takes the name of a connection of type <c>imap</c>, which holds the server and the sign-in: <c>Host</c>, <c>Port</c> (993, or 143 with
/// <c>StartTls</c>), <c>Tls</c> (<c>Implicit</c>, the default, or <c>StartTls</c>), <c>Auth:UserName</c>, and either <c>Auth:Password</c> or
/// <c>Auth:Kind</c> <c>OAuth2</c> with the settings of that kind. The connection is always encrypted and the certificate of the server has to be trusted.
/// </para>
/// <para>
/// The steps open the folder read-only, so nothing in the mailbox changes. What a message holds was written by its sender: treat every value as
/// untrusted input.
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
}
