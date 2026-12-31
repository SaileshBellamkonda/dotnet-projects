// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.NetTiller.Core.Files;

using static GoldBull.NetTiller.Protocol.Ssh.ScpScript;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The limit on the start of an SCP exchange: the time from the command to the first byte of the device, on the injected clock. A device or server that refuses the command and keeps the channel open
/// is silent for good (the SSH library of the client does not report the refusal), so without the limit the caller would wait for the time limit of the whole transfer.
/// </summary>
public sealed class ScpStartBoundTests
{
	private const string SENTENCE = "did not start in time.";

	private static readonly TimeSpan _startTimeout = TimeSpan.FromSeconds(20);

	private static readonly byte[] _content = Encoding.ASCII.GetBytes(new string('x', 4096));

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	#region The device never answers

	[Theory]
	[InlineData(FileTransferDirection.Put, false)]
	[InlineData(FileTransferDirection.Get, false)]
	[InlineData(FileTransferDirection.Put, true)]
	[InlineData(FileTransferDirection.Get, true)]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The transfer is awaited before the test ends.")]
	public async Task ACommandThatTheDeviceNeverAnswers_FailsWhenTheStartTimeoutElapses_WithAFixedSentence(FileTransferDirection direction, bool refusedByTheDevice)
	{
		await using Rig rig = await Rig.StartAsync(refusedByTheDevice ? ScpFault.None : ScpFault.Hold, refuseExec: refusedByTheDevice);
		using MemoryStream local = direction == FileTransferDirection.Put ? new MemoryStream(_content) : new MemoryStream();

		Task<FileTransferResult> transfer = rig.Provider.TransferAsync(direction, "/srv/silent.bin", local, null, _startTimeout, Ct);
		await Rig.WaitUntilAsync(() => rig.Server.ExecRequests.Count == 1 && rig.Time.LiveTimerCount == 1);
		rig.Time.Advance(_startTimeout - TimeSpan.FromMilliseconds(1));
		await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
		Assert.False(transfer.IsCompleted);
		rig.Time.Advance(TimeSpan.FromMilliseconds(1));
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => transfer.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		string verb = direction == FileTransferDirection.Put ? "upload" : "download";
		Assert.Equal($"The SCP {verb} failed. The transfer {SENTENCE}", exception.Message);
		Assert.DoesNotContain("silent.bin", exception.ToString(), StringComparison.Ordinal);
		Assert.Equal(0, rig.Time.LiveTimerCount);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The transfer is awaited before the test ends.")]
	public async Task TheTransferThroughTheInterfaceMethod_GetsTheDefaultStartTimeout()
	{
		await using Rig rig = await Rig.StartAsync(ScpFault.Hold);
		using MemoryStream local = new(_content);

		Task<FileTransferResult> transfer = rig.Provider.TransferAsync(FileTransferDirection.Put, "/srv/silent.bin", local, null, Ct);
		await Rig.WaitUntilAsync(() => rig.Server.ExecRequests.Count == 1 && rig.Time.LiveTimerCount == 1);
		rig.Time.Advance(new NetTillerOptions().FileTransferStartTimeout - TimeSpan.FromMilliseconds(1));
		await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
		Assert.False(transfer.IsCompleted);
		rig.Time.Advance(TimeSpan.FromMilliseconds(1));
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => transfer.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		Assert.EndsWith(SENTENCE, exception.Message, StringComparison.Ordinal);
		Assert.Equal(TimeSpan.FromSeconds(30), new NetTillerOptions().FileTransferStartTimeout);
	}

	[Theory]
	[InlineData(FileTransferDirection.Put)]
	[InlineData(FileTransferDirection.Get)]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The transfer is awaited before the test ends.")]
	public async Task Cancelling_WhileWaitingForTheFirstAnswer_StaysACancellation_WithinOneSecond_AndReleasesTheTimer(FileTransferDirection direction)
	{
		await using Rig rig = await Rig.StartAsync(ScpFault.Hold);
		using MemoryStream local = direction == FileTransferDirection.Put ? new MemoryStream(_content) : new MemoryStream();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		Task<FileTransferResult> transfer = rig.Provider.TransferAsync(direction, "/srv/silent.bin", local, null, _startTimeout, cancellation.Token);
		await Rig.WaitUntilAsync(() => rig.Server.ExecRequests.Count == 1 && rig.Time.LiveTimerCount == 1);
		Stopwatch stopwatch = Stopwatch.StartNew();
		await cancellation.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transfer.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(1), $"The cancellation took {stopwatch.Elapsed.TotalMilliseconds:0} ms.");
		Assert.Equal(0, rig.Time.LiveTimerCount);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	#endregion

	#region The device answers

	[Theory]
	[InlineData(FileTransferDirection.Put)]
	[InlineData(FileTransferDirection.Get)]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The transfer is awaited before the test ends.")]
	public async Task ASlowDevice_ThatAnswersBeforeTheStartTimeoutElapses_StillTransfersTheFile(FileTransferDirection direction)
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using Rig rig = await Rig.StartAsync();
		rig.Script.StartGate = gate.Task;
		rig.Script.Files["/srv/slow.bin"] = _content;
		using MemoryStream local = direction == FileTransferDirection.Put ? new MemoryStream(_content) : new MemoryStream();

		Task<FileTransferResult> transfer = rig.Provider.TransferAsync(direction, "/srv/slow.bin", local, null, _startTimeout, Ct);
		await Rig.WaitUntilAsync(() => rig.Server.ExecRequests.Count == 1 && rig.Time.LiveTimerCount == 1);
		rig.Time.Advance(_startTimeout - TimeSpan.FromSeconds(1));
		Assert.False(transfer.IsCompleted);
		gate.SetResult();
		FileTransferResult result = await transfer.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		Assert.Equal(_content.Length, result.BytesTransferred);
		Assert.Equal(_content, direction == FileTransferDirection.Put ? Assert.Single(rig.Script.Uploads).Content : local.ToArray());
	}

	[Theory]
	[InlineData(FileTransferDirection.Put)]
	[InlineData(FileTransferDirection.Get)]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The transfer is awaited before the test ends.")]
	public async Task OnceTheDeviceHasAnswered_TheStartTimeoutNoLongerApplies(FileTransferDirection direction)
	{
		// The device takes the file and then stops answering, before the final acknowledgement: the transfer is as slow as the device, within the limit of the whole transfer.
		await using Rig rig = await Rig.StartAsync(ScpFault.StallAfterBytes);
		rig.Script.StallAfterBytes = _content.Length;
		rig.Script.Files["/srv/stall.bin"] = _content;
		using MemoryStream local = direction == FileTransferDirection.Put ? new MemoryStream(_content) : new MemoryStream();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		Task<FileTransferResult> transfer = rig.Provider.TransferAsync(direction, "/srv/stall.bin", local, null, _startTimeout, cancellation.Token);
		await Rig.WaitUntilAsync(() => rig.Script.ReadyChannels == 1);
		await Task.Delay(TimeSpan.FromMilliseconds(300), Ct);
		rig.Time.Advance(_startTimeout * 10);
		await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);

		Assert.False(transfer.IsCompleted);
		Assert.Equal(0, rig.Time.LiveTimerCount);
		await cancellation.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transfer.WaitAsync(TimeSpan.FromSeconds(10), Ct));
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The transfer is awaited before the test ends.")]
	public async Task ATimeLine_IsTheFirstAnswer_AndTheHeaderAfterItIsNotBoundedAgain()
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using Rig rig = await Rig.StartAsync(ScpFault.TimeLineFirst);
		rig.Script.HeaderGate = gate.Task;
		rig.Script.Files["/srv/times.bin"] = _content;
		using MemoryStream local = new();

		Task<FileTransferResult> transfer = rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/times.bin", local, null, _startTimeout, Ct);
		await Rig.WaitUntilAsync(() => rig.Script.HeaderGateWaiting);
		await Task.Delay(TimeSpan.FromMilliseconds(200), Ct);
		rig.Time.Advance(_startTimeout * 10);
		await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);

		Assert.False(transfer.IsCompleted);
		Assert.Equal(0, rig.Time.LiveTimerCount);
		gate.SetResult();
		FileTransferResult result = await transfer.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		Assert.Equal(_content.Length, result.BytesTransferred);
		Assert.Equal(_content, local.ToArray());
	}

	#endregion

	#region Arguments

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public async Task ANonPositiveStartTimeout_IsRefused_BeforeAnythingIsOpened(int seconds)
	{
		await using Rig rig = await Rig.StartAsync();
		using MemoryStream local = new(_content);

		_ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/srv/a.bin", local, null, TimeSpan.FromSeconds(seconds), Ct));

		Assert.Empty(rig.Server.ExecRequests);
	}

	#endregion

	private sealed class Rig : IAsyncDisposable
	{
		private readonly CarrierServer _server;

		private Rig(CarrierServer server, ScpScript script, SshShellTransport transport, ManualTimeProvider time)
		{
			_server = server;
			Script = script;
			Transport = transport;
			Time = time;
			Provider = new ScpFileTransferProvider(transport.Channels, time);
		}

		internal ScpScript Script { get; }

		internal CarrierServer Server => _server;

		internal SshShellTransport Transport { get; }

		internal ManualTimeProvider Time { get; }

		internal ScpFileTransferProvider Provider { get; }

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The rig owns the server and disposes it; a failed connect disposes it here.")]
		internal static async Task<Rig> StartAsync(ScpFault fault = ScpFault.None, bool refuseExec = false)
		{
			ScpScript script = new() { Fault = fault };
			CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ExecHandler = script.Handle, RefuseExecAndStaySilent = refuseExec }, cancellationToken: Ct);
			try
			{
				SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
				return new Rig(server, script, transport, new ManualTimeProvider());
			}
			catch
			{
				await server.DisposeAsync();
				throw;
			}
		}

		internal static async Task WaitUntilAsync(Func<bool> condition)
		{
			using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
			deadline.CancelAfter(TimeSpan.FromSeconds(10));
			while (!condition())
			{
				await Task.Delay(TimeSpan.FromMilliseconds(10), deadline.Token);
			}
		}

		/// <summary>Waits (a second at most) until the server has seen the client close every exec channel it opened.</summary>
		internal async Task AssertNoChannelStaysOpenAsync()
		{
			using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
			deadline.CancelAfter(TimeSpan.FromSeconds(1));
			try
			{
				while (Script.OpenChannels + Server.SilentExecChannels > 0)
				{
					await Task.Delay(TimeSpan.FromMilliseconds(10), deadline.Token);
				}
			}
			catch (OperationCanceledException) when (!Ct.IsCancellationRequested)
			{
				Assert.Fail($"{Script.OpenChannels + Server.SilentExecChannels} exec channel(s) stayed open on the device.");
			}
		}

		public async ValueTask DisposeAsync()
		{
			await Transport.DisposeAsync();
			await _server.DisposeAsync();
		}
	}
}
