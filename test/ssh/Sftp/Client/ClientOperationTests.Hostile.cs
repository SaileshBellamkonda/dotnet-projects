// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using Microsoft.Extensions.DependencyInjection;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

// Specification: draft-ietf-secsh-filexfer-02 sections 3, 4 and 7. A server that breaks the rules or stops answering,
// and a caller that stops waiting.
public sealed partial class ClientOperationTests
{
	private static async Task<SshSftpException> FailsAsync(Func<Task> call, SshSftpStatusCode status)
	{
		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(call);
		Assert.Equal(status, failure.Status);

		return failure;
	}

	[Theory]
	[InlineData("more data than asked")]
	[InlineData("success instead of data")]
	[InlineData("a handle instead of data")]
	[InlineData("a request")]
	[InlineData("a second version")]
	[InlineData("no packet")]
	[Trait("Case", "TC-SFTP3-010")]
	public async Task ReplyThatDoesNotAnswerTheRequest_Closes(string reply)
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(new byte[100]);
		server.Override = request => request.Type != READ ? null : reply switch
		{
			"more data than asked" => [Data(request.Id, new byte[17])],
			"success instead of data" => [Status(request.Id, OK)],
			"a handle instead of data" => [Handle(request.Id, [1])],
			"a request" => [new PeerDataWriter().WriteByte(REMOVE).WriteUInt32(request.Id).WriteString("/a").ToArray()],
			"a second version" => [Version(3, [])],
			_ => [[DATA]],
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		ISshSftpFile file = await client.OpenFileAsync("/a", ForReading, Token);

		_ = await FailsAsync(async () => await file.ReadAsync(0, new byte[16], Token), SshSftpStatusCode.BadMessage);

		Assert.True(await server.ClientClosedAsync(Token));
		_ = await FailsAsync(async () => await client.RemoveFileAsync("/a", Token), SshSftpStatusCode.BadMessage);
		await file.DisposeAsync();
	}

	[Theory]
	[InlineData(0)]
	[InlineData(2)]
	[Trait("Case", "TC-SFTP3-010")]
	public async Task RealPathReplyWithoutExactlyOneName_Closes(int names)
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == REALPATH
			? [Names(request.Id, 3, [.. Enumerable.Repeat(("/x", DIRECTORY, 0UL), names)])]
			: null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		_ = await FailsAsync(async () => await client.GetRealPathAsync(".", Token), SshSftpStatusCode.BadMessage);
		Assert.True(await server.ClientClosedAsync(Token));
	}

	[Theory]
	[InlineData(READ)]
	[InlineData(READDIR)]
	[Trait("Case", "TC-SFTP3-044")]
	public async Task RepliesWithoutContentAndWithoutEnd_AreGivenUp(byte type)
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(new byte[100]);
		server.Folders["/data"] = [];
		server.Override = request => request.Type != type ? null : type == READ ? [Data(request.Id, [])] : [Names(request.Id, 3, [])];
		await using ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, EmptyReplyLimit = 5 });

		if (type == READ)
		{
			await using ISshSftpFile file = await client.OpenFileAsync("/a", ForReading, Token);
			_ = await FailsAsync(async () => await file.ReadAsync(0, new byte[16], Token), SshSftpStatusCode.Failure);
		}
		else
		{
			_ = await FailsAsync(async () => await client.ReadDirectoryAsync("/data", Token).ToListAsync(Token), SshSftpStatusCode.Failure);
			Assert.Single(server.Received(CLOSE));
		}

		Assert.Equal(5, server.Received(type).Count());
	}

	// One name that is not UTF-8 does not hide the others, and does not end the session.
	[Fact]
	[Trait("Case", "TC-SFTP3-031")]
	public async Task NameThatIsNotUtf8_IsListedAndFlagged_AndIsNoPath()
	{
		byte[] bad = [(byte)'a', 0xFF];
		await using FakeSftpServer server = new();
		server.Folders["/data"] = [];
		int reads = 0;
		server.Override = request =>
		{
			PeerDataWriter names = new PeerDataWriter().WriteByte(NAME).WriteUInt32(request.Id);

			return request.Type switch
			{
				READDIR when ++reads == 1 => [names.WriteUInt32(2).WriteString(bad).WriteString("x").WriteUInt32(0)
					.WriteString("good").WriteString("x").WriteUInt32(0).ToArray()],
				REALPATH => [names.WriteUInt32(1).WriteString(bad).WriteString("x").WriteUInt32(0).ToArray()],
				READDIR => [Status(request.Id, EOF)],
				_ => null,
			};
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		List<SshSftpEntry> entries = await client.ReadDirectoryAsync("/data", Token).ToListAsync(Token);

		Assert.Equal(["a\uFFFD", "good"], entries.Select(static entry => entry.Name));
		Assert.Equal(bad, entries[0].Attributes.UntranslatedName?.ToArray());
		_ = await FailsAsync(async () => await client.GetRealPathAsync("/a", Token), SshSftpStatusCode.InvalidFilename);
		await client.RemoveFileAsync("/data/good", Token);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-008")]
	public async Task NoMoreThanTheMost_AreOutstanding_AndEachGetsItsReply()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == REMOVE ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, MaximumOutstandingRequests = 4 });

		Task[] calls = [.. Enumerable.Range(0, 20).Select(index => client.RemoveFileAsync($"/{index}", Token).AsTask())];
		List<FakeRequest> waiting = [];

		for (int answered = 0; answered < 20; answered += waiting.Count)
		{
			waiting.Clear();

			for (FakeRequest? request = await server.NextAsync(REMOVE, Token); request is not null; request = await server.NextWithinAsync(REMOVE, Pause, Token))
			{
				waiting.Add(request);
			}

			Assert.InRange(waiting.Count, 1, 4);

			foreach (FakeRequest request in waiting)
			{
				await server.SendAsync(Status(request.Id, OK), Token);
			}
		}

		await Task.WhenAll(calls);
		Assert.Equal(20, server.Received(REMOVE).Select(static request => request.Id).Distinct().Count());
	}

	// A request that was given up still counts until its reply is there, and that reply is taken without complaint.
	[Fact]
	[Trait("Case", "TC-SFTP3-008")]
	public async Task CancelledRequests_CountUntilTheirReplies_AndUnsentOnesAreNotSent()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == REMOVE ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, MaximumOutstandingRequests = 1 });
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task first = client.RemoveFileAsync("/first", cancel.Token).AsTask();
		FakeRequest sent = await server.NextAsync(REMOVE, Token);
		Task queued = client.RemoveFileAsync("/queued", cancel.Token).AsTask();
		await cancel.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await first);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await queued);

		Task next = client.RemoveFileAsync("/next", Token).AsTask();
		Assert.Null(await server.NextWithinAsync(REMOVE, Pause, Token));

		await server.SendAsync(Status(sent.Id, OK), Token);
		FakeRequest after = await server.NextAsync(REMOVE, Token);
		await server.SendAsync(Status(after.Id, OK), Token);
		await next;

		Assert.Equal(["/first", "/next"], server.Received(REMOVE).Select(static request => request.Read().ReadText()));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await client.RemoveFileAsync("/never", cancel.Token));
	}

	// A server that stops reading holds up what is sent; a call given up while it waits there is never sent.
	[Fact]
	[Trait("Case", "TC-SFTP3-008")]
	public async Task RequestCancelledBeforeItWasSent_IsNotSent()
	{
		using ManualResetEventSlim reading = new();
		await using FakeSftpServer server = new();
		server.Override = request =>
		{
			if (request.Type == REMOVE && request.Read().ReadText() == "/hold")
			{
				reading.Wait(Token);
			}

			return null;
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		Task hold = client.RemoveFileAsync("/hold", Token).AsTask();
		_ = await server.NextAsync(REMOVE, Token);

		// More than the channel takes without being read.
		Task large = client.RemoveFileAsync("/" + new string('a', 4 * 1024 * 1024), Token).AsTask();
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task queued = client.RemoveFileAsync("/queued", cancel.Token).AsTask();
		await cancel.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await queued);
		reading.Set();

		await Task.WhenAll(hold, large);
		await client.RemoveFileAsync("/last", Token);
		Assert.Equal(3, server.Received(REMOVE).Count());
		Assert.DoesNotContain(server.Received(REMOVE), static request => request.Read().ReadText() == "/queued");
	}

	[Theory]
	[InlineData(OPEN)]
	[InlineData(OPENDIR)]
	[Trait("Case", "TC-SFTP3-033")]
	public async Task HandleThatArrivesAfterTheCallerGaveUp_IsClosed(byte type)
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == type ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task call = type == OPEN
			? client.OpenFileAsync("/a", ForReading, cancel.Token).AsTask()
			: client.ReadDirectoryAsync("/a", cancel.Token).ToListAsync(Token).AsTask();
		FakeRequest open = await server.NextAsync(type, Token);
		await cancel.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await call);

		await server.SendAsync(Handle(open.Id, "late"u8), Token);

		Assert.Equal("late", (await server.NextAsync(CLOSE, Token)).Read().ReadText());
	}

	// The caller is not kept waiting for a server that does not answer, and the handle is closed all the same.
	[Fact]
	[Trait("Case", "TC-SFTP3-033")]
	public async Task CancelledListing_ClosesItsHandleWithoutWaiting()
	{
		await using FakeSftpServer server = new();
		server.Folders["/data"] = ["a"];
		server.Override = request => request.Type is READDIR or CLOSE ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, MaximumOutstandingRequests = 1 });
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task listing = client.ReadDirectoryAsync("/data", cancel.Token).ToListAsync(Token).AsTask();
		_ = await server.NextAsync(READDIR, Token);
		await cancel.CancelAsync();

		// Well before a close would be given up.
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listing.WaitAsync(TimeSpan.FromSeconds(10), Token));
		Assert.Equal("h1", (await server.NextAsync(CLOSE, Token)).Read().ReadText());
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-016")]
	public async Task CloseThatIsNeverAnswered_LetsTheCallerGoAfterAWhile()
	{
		ManualTimeProvider clock = new();
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == CLOSE ? [] : null;
		SshSftpClientFactory factory = new(new SshSftpClientOptions { Enabled = true }, clock);
		server.Start();
		await using ISshSftpClient client = await factory.OpenAsync(server.Connection, Token);
		ISshSftpFile file = await client.OpenFileAsync("/a", ForWriting, Token);

		Task closing = file.DisposeAsync().AsTask();
		_ = await server.NextAsync(CLOSE, Token);
		clock.Advance(TimeSpan.FromSeconds(29));
		Assert.False(closing.IsCompleted);
		clock.Advance(TimeSpan.FromSeconds(1));

		await closing.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-010")]
	public async Task SessionThatTheServerEnds_FailsWhatWaits_AsALostConnection()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == REMOVE ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		Task call = client.RemoveFileAsync("/a", Token).AsTask();
		_ = await server.NextAsync(REMOVE, Token);

		await server.Connection.Peer.CompleteWritesAsync(Token);

		_ = await FailsAsync(() => call, SshSftpStatusCode.ConnectionLost);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-010")]
	public async Task DisposedClient_FailsWhatWaits_AndTakesNoFurtherCall()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == REMOVE ? [] : null;
		ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, MaximumOutstandingRequests = 1 });
		Task sent = client.RemoveFileAsync("/a", Token).AsTask();
		Task queued = client.RemoveFileAsync("/b", Token).AsTask();
		_ = await server.NextAsync(REMOVE, Token);

		await client.DisposeAsync();
		await client.DisposeAsync();

		_ = await FailsAsync(() => sent, SshSftpStatusCode.NoConnection);
		_ = await FailsAsync(() => queued, SshSftpStatusCode.NoConnection);
		await Assert.ThrowsAsync<ObjectDisposedException>(async () => await client.RemoveFileAsync("/c", Token));
		Assert.True(await server.ClientClosedAsync(Token));
	}

	[Theory]
	[InlineData(7, SshSftpStatusCode.BadMessage)]
	[InlineData(2, SshSftpStatusCode.OperationUnsupported)]
	[Trait("Case", "TC-SFTP3-007")]
	public async Task AnswerWithAVersionThatWasNotOffered_OpensNothing(int version, SshSftpStatusCode status)
	{
		await using FakeSftpServer server = new() { AnswerVersion = version };

		_ = await FailsAsync(async () => await server.OpenClientAsync(Token), status);

		Assert.True(await server.ClientClosedAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-001")]
	public async Task Opening_AsksForTheSubsystem_AndUsesTheVersionAnswered()
	{
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		Assert.Equal(3, client.Version);
		Assert.Equal(["session"], server.Connection.Opened);
		Assert.Equal("subsystem", Assert.Single(server.Connection.Channel.Requests).Name);
		Assert.Equal(6u, Assert.Single(server.Received(INIT)).Id);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-001")]
	public async Task RefusedSubsystem_OpensNothing()
	{
		await using FakeSftpServer server = new();
		server.Connection.Channel.Refuses = true;

		_ = await FailsAsync(async () => await server.OpenClientAsync(Token), SshSftpStatusCode.OperationUnsupported);

		Assert.True(server.Connection.Closed.IsCompleted);
		Assert.Empty(server.Requests);
	}

	[Theory]
	[InlineData(2, 6, 64, 32768, 3)]
	[InlineData(3, 7, 64, 32768, 3)]
	[InlineData(5, 4, 64, 32768, 3)]
	[InlineData(3, 6, 0, 32768, 3)]
	[InlineData(3, 6, 64, 0, 3)]
	[InlineData(3, 6, 64, 16777217, 3)]
	[InlineData(3, 6, 64, 32768, 0)]
	[Trait("Case", "TC-SFTP3-003")]
	public async Task SettingOutOfItsRange_FailsBeforeAnyRequest(int minimum, int maximum, int outstanding, int length, int empty)
	{
		await using FakeSftpServer server = new();
		SshSftpClientOptions options = new()
		{
			Enabled = true,
			MinimumVersion = minimum,
			MaximumVersion = maximum,
			MaximumOutstandingRequests = outstanding,
			RequestLength = length,
			EmptyReplyLimit = empty,
		};

		await Assert.ThrowsAsync<InvalidOperationException>(async () => await new SshSftpClientFactory(options).OpenAsync(server.Connection, Token));

		Assert.Empty(server.Connection.Opened);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("files")]
	[Trait("Case", "TC-SFTP3-003")]
	public async Task AddedClient_IsOffUntilItsSettingsEnableIt(string? name)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = name is null ? services.AddSshClient() : services.AddSshClient(name);
		builder.ConfigureChannels(channels => channels.AddSftpClient("tests"));
		await using ServiceProvider provider = services.BuildServiceProvider();
		ISshSftpClientFactory factory = name is null
			? provider.GetRequiredService<ISshSftpClientFactory>()
			: provider.GetRequiredKeyedService<ISshSftpClientFactory>(name);
		await using FakeSftpServer server = new();

		await Assert.ThrowsAsync<InvalidOperationException>(async () => await factory.OpenAsync(server.Connection, Token));

		Assert.Empty(server.Connection.Opened);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-001")]
	public async Task AddedAndEnabledClient_Opens()
	{
		ServiceCollection services = new();
		services.AddSshClient().ConfigureChannels(channels => channels.AddSftpClient("tests", static options => options.Enabled = true));
		await using ServiceProvider provider = services.BuildServiceProvider();
		await using FakeSftpServer server = new();
		server.Start();

		await using ISshSftpClient client = await provider.GetRequiredService<ISshSftpClientFactory>().OpenAsync(server.Connection, Token);

		Assert.Equal(3, client.Version);
		Assert.Single(server.Received(INIT));
	}
}
