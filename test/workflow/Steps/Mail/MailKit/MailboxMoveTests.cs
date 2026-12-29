// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Which commands a move sends to a server with and without <c>MOVE</c> and <c>UIDPLUS</c>.</summary>
/// <remarks>The commands are those of RFC 6851 (<c>MOVE</c>) and RFC 4315 (<c>UIDPLUS</c>).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MailboxMoveTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Moving_OnAServerWithMove_SendsOneMove()
	{
		FakeImapServer server = Server("MOVE UIDPLUS");
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);

		MailboxMoveResultV1 result = await MoveAsync(server).ConfigureAwait(true);

		Assert.False(result.AlreadyDone);
		Assert.Equal(41u, result.DestinationUid);
		Assert.Equal(9u, result.DestinationUidValidity);
		Assert.Equal("UID MOVE 3 Archive", Assert.Single(Changes(server)));
	}

	// The copy comes first, and only the one UID is expunged
	[Fact]
	public async Task Moving_OnAServerWithUidPlusOnly_CopiesThenExpungesThatUidOnly()
	{
		FakeImapServer server = Server("UIDPLUS");
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);

		MailboxMoveResultV1 result = await MoveAsync(server).ConfigureAwait(true);

		Assert.Equal(41u, result.DestinationUid);
		Assert.Equal(["UID COPY 3 Archive", "UID STORE 3 +FLAGS.SILENT (\\Deleted)", "UID EXPUNGE 3"], Changes(server));
	}

	[Fact]
	public async Task Moving_WhenTheCopyIsRefused_DeletesNothing()
	{
		FakeImapServer server = Server("UIDPLUS", refused: "COPY");
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync(server)).ConfigureAwait(true);

		Assert.Equal("UID COPY 3 Archive", Assert.Single(Changes(server)));
	}

	[Fact]
	public async Task Moving_WhenTheMoveIsRefused_Fails()
	{
		FakeImapServer server = Server("MOVE", refused: "MOVE");
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync(server)).ConfigureAwait(true);
	}

	// Without both, the only expunge there is would remove every message that is marked as deleted
	[Fact]
	public async Task Moving_OnAServerWithNeither_ChangesNothing()
	{
		FakeImapServer server = Server(string.Empty);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync(server)).ConfigureAwait(true);

		Assert.Contains("UIDPLUS", exception.Message, StringComparison.Ordinal);
		Assert.Empty(Changes(server));
	}

	[Theory]
	[InlineData("MOVE UIDPLUS")]
	[InlineData("")]
	public async Task Moving_AUidThatIsGone_IsAlreadyDone(string extensions)
	{
		FakeImapServer server = Server(extensions, found: string.Empty);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);

		MailboxMoveResultV1 result = await MoveAsync(server).ConfigureAwait(true);

		Assert.True(result.AlreadyDone);
		Assert.Null(result.DestinationUid);
		Assert.Empty(Changes(server));
	}

	// The copy would be accepted and the delete refused, so every run would add a copy
	[Theory]
	[InlineData("UIDPLUS")]
	[InlineData("MOVE UIDPLUS")]
	public async Task Moving_OutOfAReadOnlyFolder_ChangesNothing(string extensions)
	{
		FakeImapServer server = Server(extensions);
		server.ReadOnly = true;
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync(server)).ConfigureAwait(true);

		Assert.Empty(Changes(server));
		Assert.Contains("read-only", exception.Message, StringComparison.Ordinal);
	}

	// Another UID validity says nothing about where the message is, so that is no success
	[Theory]
	[InlineData(8u, "Archive", "UID validity")]
	[InlineData(7u, "Missing", "no folder")]
	[InlineData(7u, "INBOX", "already in")]
	[InlineData(7u, "inbox", "already in")]
	[InlineData(7u, "a*", "folder name")]
	public async Task Moving_WhereItCannotGo_ChangesNothing(uint uidValidity, string destination, string expected)
	{
		FakeImapServer server = Server("MOVE UIDPLUS");
		server.UidValidity = uidValidity;
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync(server, destination)).ConfigureAwait(true);

		Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
		Assert.Empty(Changes(server));
	}

	// Every command that changes a mailbox, without its tag
	private static List<string> Changes(FakeImapServer server) =>
	[
		.. server.Lines
			.Select(static line => line[(line.IndexOf(' ', StringComparison.Ordinal) + 1)..])
			.Where(static command => command.Split(' ') is [var first, ..]
				&& (first is "EXPUNGE" or "CLOSE" or "COPY" or "STORE" or "MOVE" or "APPEND" or "DELETE"
					|| (first == "UID" && !command.StartsWith("UID SEARCH", StringComparison.Ordinal) && !command.StartsWith("UID FETCH", StringComparison.Ordinal)))),
	];

	private static FakeImapServer Server(string extensions, string? refused = null, string found = " 3")
	{
		string capabilities = $"IMAP4rev1 AUTH=PLAIN {extensions}".TrimEnd();
		return new FakeImapServer
		{
			Greeting = $"* OK [CAPABILITY {capabilities}] ready",
			Capabilities = capabilities,
			Handle = async command =>
			{
				string? reply = command.Name == refused ? "NO refused"
					: command.Name switch
					{
						"COPY" => "OK [COPYUID 9 3 41] done",
						"MOVE" => "OK done",
						_ => null,
					};
				if (command.Name == "SEARCH")
				{
					await command.WriteAsync($"* SEARCH{found}\r\n{command.Tag} OK done\r\n").ConfigureAwait(false);
					return true;
				}

				if (reply is null)
				{
					return false;
				}

				if (command.Name == "MOVE" && refused is null)
				{
					await command.WriteAsync("* OK [COPYUID 9 3 41] moved\r\n* 1 EXPUNGE\r\n").ConfigureAwait(false);
				}

				await command.WriteAsync($"{command.Tag} {reply}\r\n").ConfigureAwait(false);
				return true;
			},
		};
	}

	private static async Task<MailboxMoveResultV1> MoveAsync(FakeImapServer server, string destination = "Archive")
	{
		ServiceProvider provider = MailboxHost.Services(MailboxHost.Connection("box", server.Port)).BuildServiceProvider();
		await using ConfiguredAsyncDisposable scope = provider.ConfigureAwait(false);
		return await provider.Steps()
			.MoveV1Async(new MailboxMoveRequestV1("box", 3, 7, destination), cancellationToken: Token)
			.ConfigureAwait(false);
	}
}
