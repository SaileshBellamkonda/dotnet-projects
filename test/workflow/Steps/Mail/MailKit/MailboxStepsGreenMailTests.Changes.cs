// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;

using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;

using Microsoft.Extensions.DependencyInjection;

using MimeKit;

namespace GoldBull.Workflow.Steps.Mail;

/// <content>Save and move against the real server, which has <c>MOVE</c> and <c>UIDPLUS</c>.</content>
public sealed partial class MailboxStepsGreenMailTests
{
	[Fact]
	public async Task Saving_WritesTheBytesOfTheAttachment_AndMarksNothingAsSeen()
	{
		using AttachmentFolder local = new();
		using ServiceProvider provider = Host(options => options.AllowedRoots.Add(local.Allowed));
		byte[] bytes = [.. Enumerable.Range(0, 100_000).Select(static value => (byte)value)];
		using MimeMessage message = Message("a@example.test", "b@example.test", "Data", "unused");
		BodyBuilder body = new() { TextBody = "attached" };
		_ = await body.Attachments.AddAsync("data.bin", new MemoryStream(bytes), Token).ConfigureAwait(true);
		message.Body = body.ToMessageBody();
		(string folder, uint uidValidity, IReadOnlyList<uint> uids) = await greenMail.CreateFolderAsync(Token, message).ConfigureAwait(true);
		string target = Path.Combine(local.Allowed, "saved.bin");

		MailboxSaveAttachmentResultV1 result = await provider.Steps()
			.SaveAttachmentV1Async(new MailboxSaveAttachmentRequestV1("box", uids[0], uidValidity, 0, target, folder), cancellationToken: Token)
			.ConfigureAwait(true);
		MailboxSearchResultV1 unseen = await provider.Steps()
			.SearchV1Async(new MailboxSearchRequestV1("box", folder, UnseenOnly: true), cancellationToken: Token)
			.ConfigureAwait(true);

		Assert.Equal(bytes, await File.ReadAllBytesAsync(target, Token).ConfigureAwait(true));
		Assert.Equal(bytes.Length, result.ByteCount);
		Assert.Equal("data.bin", result.Name);
		Assert.Equal(uids[0], Assert.Single(unseen.Uids));
	}

	// A message somebody else marked as deleted stays: a move expunges nothing but what it moves
	[Fact]
	public async Task Moving_MovesTheOneMessage_AndRunningItAgainIsAlreadyDone()
	{
		using ServiceProvider provider = Host();
		(string source, uint uidValidity, IReadOnlyList<uint> uids) = await greenMail.CreateFolderAsync(
			Token,
			Message("a@example.test", "b@example.test", "Move me", "one"),
			Message("a@example.test", "b@example.test", "Marked", "two")).ConfigureAwait(true);
		(string destination, _, _) = await greenMail.CreateFolderAsync(Token).ConfigureAwait(true);
		await MarkDeletedAsync(source, uids[1]).ConfigureAwait(true);
		MailboxMoveRequestV1 request = new("box", uids[0], uidValidity, destination, source);

		MailboxMoveResultV1 first = await provider.Steps().MoveV1Async(request, cancellationToken: Token).ConfigureAwait(true);
		MailboxMoveResultV1 second = await provider.Steps().MoveV1Async(request, cancellationToken: Token).ConfigureAwait(true);
		MailboxSearchResultV1 left = await SearchAsync(provider, source).ConfigureAwait(true);
		MailboxSearchResultV1 moved = await SearchAsync(provider, destination).ConfigureAwait(true);

		Assert.False(first.AlreadyDone);
		Assert.True(second.AlreadyDone);
		Assert.Equal(uids[1], Assert.Single(left.Uids));
		Assert.Equal(first.DestinationUid, Assert.Single(moved.Uids));
		Assert.Equal(first.DestinationUidValidity, moved.UidValidity);
	}

	// The connection admits the steps that read and not the one that changes
	[Fact]
	public async Task Moving_WithAConnectionThatDoesNotAdmitTheStep_Fails()
	{
		Dictionary<string, string?> settings =
			MailboxHost.Connection("box", greenMail.RequirePort(), GreenMailFixture.USER, GreenMailFixture.PASSWORD);
		settings["Connections:box:AllowedSteps:0"] = "Email/Read";
		using ServiceProvider provider = MailboxHost.Services(settings).BuildServiceProvider();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().MoveV1Async(
			new MailboxMoveRequestV1("box", 1, 1, "Archive"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains(nameof(ConnectionFailureReason.StepNotAllowed), exception.Message, StringComparison.Ordinal);
	}

	private static Task<MailboxSearchResultV1> SearchAsync(ServiceProvider provider, string folder)
		=> provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box", folder), cancellationToken: Token);

	private async Task MarkDeletedAsync(string name, uint uid)
	{
		using ImapClient client = new();
		await client.ConnectAsync("127.0.0.1", greenMail.RequirePort(), SecureSocketOptions.None, Token).ConfigureAwait(false);
		await client.AuthenticateAsync(GreenMailFixture.USER, GreenMailFixture.PASSWORD, Token).ConfigureAwait(false);
		IMailFolder folder = await client.GetFolderAsync(name, Token).ConfigureAwait(false);
		_ = await folder.OpenAsync(FolderAccess.ReadWrite, Token).ConfigureAwait(false);
		_ = await folder.StoreAsync(new MailKit.UniqueId(uid), new StoreFlagsRequest(StoreAction.Add, MessageFlags.Deleted), Token).ConfigureAwait(false);
		await client.DisconnectAsync(quit: true, Token).ConfigureAwait(false);
	}
}
