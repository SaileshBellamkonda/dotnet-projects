// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation;

public sealed partial class HostileNetworkTests
{
	[Fact]
	[Trait("Case", "TC-SEPARATION-107")]
	public async Task AnswerToNoRequest_IsAViolation()
	{
		await LoginAsync();

		await SendAsync(new SshMonitorGlobalReply { RequestId = 1, Outcome = (byte)SshMonitorGlobalOutcome.Answered, Succeeded = true });

		await AssertViolationAsync(SshMonitorViolation.OutOfState, SshMonitorMessageType.GlobalReply);
	}

	// The process does not read: the first request is being written and the second waits its turn.
	[Fact]
	[Trait("Case", "TC-SEPARATION-115")]
	public async Task RequestsGivenUpWhileTheProcessDoesNotRead_EndAtOnceAndSpoilNothing()
	{
		await LoginAsync();
		_network.Incoming.Capacity = 64;
		using CancellationTokenSource first = CancellationTokenSource.CreateLinkedTokenSource(Token);
		using CancellationTokenSource second = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<SshRequestReply> writing = _dispatcher.SendGlobalRequestAsync(Ask("first@contoso.example"), first.Token).AsTask();
		Task<SshRequestReply> queued = _dispatcher.SendGlobalRequestAsync(Ask("second@contoso.example"), second.Token).AsTask();

		await second.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
		await first.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => writing);

		SshMonitorGlobalRequest arrived = Assert.IsType<SshMonitorGlobalRequest>(await ReadAsync());
		Task<SshRequestReply> next = _dispatcher.SendGlobalRequestAsync(Ask("third@contoso.example"), Token).AsTask();
		SshMonitorGlobalRequest after = Assert.IsType<SshMonitorGlobalRequest>(await ReadAsync());
		await SendAsync(new SshMonitorGlobalReply { RequestId = after.RequestId, Outcome = (byte)SshMonitorGlobalOutcome.Answered, Succeeded = true });

		Assert.Equal("first@contoso.example", arrived.Name);
		Assert.Equal("third@contoso.example", after.Name);
		Assert.True((await next).Succeeded);
		Assert.Equal(0, _killed);
	}

	private static SshRequest Ask(string name) => new(name, new byte[4096], WantReply: true);
}
