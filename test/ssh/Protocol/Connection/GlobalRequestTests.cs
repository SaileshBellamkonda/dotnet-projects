// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>Global requests and their replies (RFC 4254 section 4).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class GlobalRequestTests
{
	private const string KNOWN = "known@goldbull.test";

	[Fact]
	[Trait("Case", "TC-CONN-001")]
	public async Task KnownRequest_GetsItsData()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { GlobalRequestHandlers = [new DelegateGlobalRequestHandler(KNOWN)] });

		await peer.SendAsync(ConnectionWire.GlobalRequest(KNOWN, wantReply: true, "data"u8));

		PeerDataReader reply = await peer.ExpectAsync(SshMessageNumbers.REQUEST_SUCCESS);
		Assert.Equal(4, reply.Remaining);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CONN-002")]
	public async Task UnknownRequest_FailsOnlyWhenAReplyIsWanted(bool wantReply)
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();

		await peer.SendAsync(ConnectionWire.GlobalRequest("unknown@goldbull.test", wantReply));

		if (wantReply)
		{
			await peer.ExpectAsync(SshMessageNumbers.REQUEST_FAILURE);
		}

		await peer.ExpectSilenceAsync();
	}

	[Fact]
	[Trait("Case", "TC-CONN-003")]
	public async Task Replies_KeepTheOrderOfTheRequests()
	{
		TaskCompletionSource<SshRequestReply> first = new(TaskCreationOptions.RunContinuationsAsynchronously);
		SshConnectionOptions options = new()
		{
			GlobalRequestHandlers =
			[
				new DelegateGlobalRequestHandler(KNOWN, request => request.Data.Span[0] == 1
					? first.Task
					: Task.FromResult(new SshRequestReply(true, request.Data.ToArray()))),
			],
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);

		foreach (byte index in (byte[])[1, 2, 3])
		{
			await peer.SendAsync(ConnectionWire.GlobalRequest(KNOWN, wantReply: true, [index]));
		}

		first.SetResult(new SshRequestReply(true, new byte[] { 1 }));

		foreach (byte index in (byte[])[1, 2, 3])
		{
			Assert.Equal(index, (await peer.ExpectAsync(SshMessageNumbers.REQUEST_SUCCESS)).ReadByte());
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CONN-004")]
	public async Task ReplyWithNothingOutstanding_Disconnects(bool ofAChannel)
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		uint number = 0;

		if (ofAChannel)
		{
			(_, number) = await peer.OpenFromSutAsync();
		}

		await peer.SendAsync(ofAChannel ? ConnectionWire.ChannelSuccess(number) : ConnectionWire.RequestSuccess());

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-CONN-005")]
	public async Task LateReply_BelongsToTheRequestThatTimedOut()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(peer.Token);
		SshRequest request = new(KNOWN, default, WantReply: true);
		Task<SshRequestReply> first = peer.Connection.SendGlobalRequestAsync(request, timeout.Token).AsTask();
		await peer.ExpectAsync(SshMessageNumbers.GLOBAL_REQUEST);
		await timeout.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);

		Task<SshRequestReply> second = peer.Connection.SendGlobalRequestAsync(request, peer.Token).AsTask();
		await peer.ExpectAsync(SshMessageNumbers.GLOBAL_REQUEST);
		await peer.SendAsync(ConnectionWire.RequestSuccess("late"u8));
		await peer.SendAsync(ConnectionWire.RequestFailure());

		Assert.False((await second).Succeeded);
	}

	[Theory]
	[InlineData("ping@example.com", true)]
	[InlineData("ping", false)]
	[Trait("Case", "TC-CONN-042")]
	public async Task PrivateName_ReachesItsHandler(string name, bool registered)
	{
		SshConnectionOptions options = new() { GlobalRequestHandlers = [new DelegateGlobalRequestHandler("ping@example.com")] };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);

		await peer.SendAsync(ConnectionWire.GlobalRequest(name, wantReply: true));

		await peer.ExpectAsync(registered ? SshMessageNumbers.REQUEST_SUCCESS : SshMessageNumbers.REQUEST_FAILURE);
	}

	[Fact]
	[Trait("Case", "TC-CONN-043")]
	public async Task LaterFailure_DoesNotOvertake()
	{
		const string FAILS = "fails@goldbull.test";
		const string FAST = "fast@goldbull.test";
		TaskCompletionSource<SshRequestReply> first = new(TaskCreationOptions.RunContinuationsAsynchronously);
		SshConnectionOptions options = new()
		{
			GlobalRequestHandlers =
			[
				new DelegateGlobalRequestHandler(KNOWN, _ => first.Task),
				new DelegateGlobalRequestHandler(FAILS, static _ => Task.FromException<SshRequestReply>(new InvalidOperationException("failed"))),
				new DelegateGlobalRequestHandler(FAST),
			],
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);

		foreach (string name in (string[])[KNOWN, FAILS, FAST])
		{
			await peer.SendAsync(ConnectionWire.GlobalRequest(name, wantReply: true));
		}

		first.SetResult(new SshRequestReply(true, default));

		foreach (byte expected in (byte[])[SshMessageNumbers.REQUEST_SUCCESS, SshMessageNumbers.REQUEST_FAILURE, SshMessageNumbers.REQUEST_SUCCESS])
		{
			await peer.ExpectAsync(expected);
		}
	}
}
