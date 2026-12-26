// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Separation.Protocol;
using GoldBull.Ssh.Server.Separation.Remote;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>The network process's end of the channel gives each reply to the request it answers.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinkTests : IAsyncDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly InMemoryCarrier _network;
	private readonly InMemoryCarrier _monitor;
	private readonly TaskCompletionSource<SshMonitorMessage> _unsolicited = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly SshMonitorLink _link;
	private readonly Task _reading;

	public LinkTests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(30));
		(_network, _monitor) = InMemoryCarrier.CreatePair();
		_link = new SshMonitorLink(_network.Stream, (message, cancellationToken) =>
		{
			_ = _unsolicited.TrySetResult(message);

			return ValueTask.CompletedTask;
		});
		_reading = _link.RunAsync(Token);
	}

	private CancellationToken Token => _timeout.Token;

	public async ValueTask DisposeAsync()
	{
		await _monitor.DisposeAsync();
		await _reading.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		_link.Dispose();
		await _network.DisposeAsync();
		_timeout.Dispose();
	}

	// Replies out of order reach their own requests; the number zero goes to the handler.
	[Fact]
	[Trait("Case", "TC-SEPARATION-016")]
	public async Task Replies_OutOfOrder_ReachTheirRequests()
	{
		using SshMonitorExchange first = await _link.OpenAsync(new SshMonitorOpenSession(), Token);
		using SshMonitorExchange second = await _link.OpenAsync(new SshMonitorOpenSession(), Token);
		SshMonitorMessage request = await ReadRequestAsync();
		_ = await ReadRequestAsync();

		await AnswerAsync(new SshMonitorOpened { Correlation = second.Correlation, Id = 2 });
		await AnswerAsync(new SshMonitorDisconnect { Reason = 11 });
		await AnswerAsync(new SshMonitorOpened { Correlation = request.Correlation, Id = 1 });

		Assert.Equal(1U, Assert.IsType<SshMonitorOpened>(await first.ReadAsync(Token)).Id);
		Assert.Equal(2U, Assert.IsType<SshMonitorOpened>(await second.ReadAsync(Token)).Id);
		Assert.Equal(11U, Assert.IsType<SshMonitorDisconnect>(await _unsolicited.Task.WaitAsync(Token)).Reason);
	}

	// A monitor that goes away leaves nothing waiting.
	[Fact]
	[Trait("Case", "TC-SEPARATION-017")]
	public async Task ChannelEnd_FailsWhatWaits()
	{
		using SshMonitorExchange exchange = await _link.OpenAsync(new SshMonitorOpenSession(), Token);

		await _monitor.DisposeAsync();

		_ = await Assert.ThrowsAsync<IOException>(async () => await exchange.ReadAsync(Token));
		await _reading.WaitAsync(Token);
		_ = await Assert.ThrowsAsync<IOException>(async () => await _link.OpenAsync(new SshMonitorOpenSession(), Token));
	}

	private async Task<SshMonitorMessage> ReadRequestAsync() =>
		Assert.IsType<SshMonitorOpenSession>(
			await SshMonitorCodec.ReadAsync(_monitor.Stream, SshMonitorSender.NetworkProcess, Token));

	private async Task AnswerAsync(SshMonitorMessage reply)
	{
		ArrayBufferWriter<byte> frame = new();
		SshMonitorCodec.Write(reply, frame);
		await _monitor.Stream.WriteAsync(frame.WrittenMemory, Token);
	}
}
