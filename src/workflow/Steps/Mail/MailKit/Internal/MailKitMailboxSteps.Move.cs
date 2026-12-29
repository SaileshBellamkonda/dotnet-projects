// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;

using UniqueId = MailKit.UniqueId;

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <content>Moving a message, so that it is never lost and no other message is expunged.</content>
internal sealed partial class MailKitMailboxSteps
{
	/// <inheritdoc/>
	public Task<MailboxMoveResultV1> MoveV1Async(MailboxMoveRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync(
			request.Connection,
			context,
			() =>
			{
				Check(request.Folder);
				Check(request.Destination);
				CheckUid(request.Uid, request.UidValidity);
			},
			request.Folder,
			FolderAccess.ReadWrite,
			(client, folder, token) => MoveAsync(client, folder, request, token),
			cancellationToken);
	}

	private static async Task<MailboxMoveResultV1> MoveAsync(
		ImapClient client, IMailFolder folder, MailboxMoveRequestV1 request, CancellationToken cancellationToken)
	{
		// A server takes a copy out of a read-only folder and then refuses the delete, so every run would add a copy
		if (folder.Access != FolderAccess.ReadWrite)
		{
			throw Refused("The folder is read-only, so nothing was moved.");
		}

		CheckValidity(folder, request.Uid, request.UidValidity);
		IMailFolder destination = await FindAsync(client, request.Destination, cancellationToken).ConfigureAwait(false);
		if (string.Equals(destination.FullName, folder.FullName, StringComparison.Ordinal))
		{
			throw Refused("The message is already in the destination folder.");
		}

		UniqueId uid = new(request.Uid);
		IList<UniqueId> found = await folder.SearchAsync(SearchQuery.Uids([uid]), cancellationToken).ConfigureAwait(false);
		if (found.Count == 0)
		{
			return new MailboxMoveResultV1(AlreadyDone: true, DestinationUid: null, DestinationUidValidity: null);
		}

		UniqueId? moved;
		if (client.Capabilities.Contains(ImapCapability.Move))
		{
			moved = await folder.MoveToAsync(uid, destination, cancellationToken).ConfigureAwait(false);
		}
		else if (client.Capabilities.Contains(ImapCapability.UidPlus))
		{
			// The copy first: a failure after it leaves the message in both folders, never in neither
			moved = await folder.CopyToAsync(uid, destination, cancellationToken).ConfigureAwait(false);
			_ = await folder.StoreAsync(uid, new StoreFlagsRequest(StoreAction.Add, MessageFlags.Deleted) { Silent = true }, cancellationToken)
				.ConfigureAwait(false);
			await folder.ExpungeAsync([uid], cancellationToken).ConfigureAwait(false);
		}
		else
		{
			// Without UIDPLUS only every message marked as deleted can be expunged at once, others included
			throw Refused("The server offers neither MOVE nor UIDPLUS, so one message cannot be moved without expunging others.");
		}

		return new MailboxMoveResultV1(AlreadyDone: false, moved?.Id, moved is { Validity: > 0 } known ? known.Validity : null);
	}
}
