// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// What is delayed, the burst allowance and the limiter of a consumer.
public sealed partial class ThrottlingTests
{
	private async Task<SftpHost> StartAsync(Action<SshSftpServerOptions> options, ISshSftpFileSystemProvider? files = null) =>
		await SftpHost.StartAsync(Token, new SftpHostSettings { TimeProvider = _time, Options = options, Files = files });

	[Fact]
	[Trait("Case", "TC-SFTPSRV-026")]
	public async Task Writes_AreHeldBackToo()
	{
		await using SftpHost host = await StartAsync(options => options.MaximumBytesPerSecondPerSession = CHUNK);
		SftpClient client = await host.OpenAsync(Token);

		Task<uint> upload = client.UploadAsync("a", new byte[CHUNK], Token);
		await AdvanceAsync(TimeSpan.FromSeconds(0.5), upload);
		Assert.False(upload.IsCompleted);
		await AdvanceAsync(TimeSpan.FromSeconds(0.6), upload);

		Assert.Equal(OK, await upload);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-026")]
	public async Task BurstAllowance_PassesAtOnce()
	{
		await using SftpHost host = await StartAsync(options =>
		{
			options.MaximumBytesPerSecondPerSession = 1;
			options.BandwidthBurstBytes = 2 * CHUNK;
		});
		SftpClient client = await host.OpenAsync(Token);

		// The clock never moves.
		Assert.Equal(OK, await client.UploadAsync("a", new byte[2 * CHUNK], Token));
	}

	// The waits of a session that is gone are given up, and what it had open is closed.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-026")]
	public async Task ClientThatLeavesWhileHeldBack_EndsItsSession()
	{
		await using MemoryFiles files = new();
		files.Files["/a"] = new byte[CHUNK];
		await using SftpHost host = await StartAsync(options => options.MaximumBytesPerSecondPerSession = 1, files);
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;
		_ = await client.SendAsync(READ, Token, fields => fields.WriteString(handle).WriteUInt64(0).WriteUInt32(CHUNK));

		// The read is held back for the time its bytes take at one a second.
		while (!_time.HasTimerDueIn(TimeSpan.FromSeconds(CHUNK)))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}

		await client.DisposeAsync();

		while (files.OpenHandles > 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-027")]
	public async Task LimiterOfAConsumer_IsGivenWhatIsTransferred()
	{
		using Recording limiter = new();
		SftpHostSettings settings = new()
		{
			Options = options => options.MaximumBytesPerSecondPerUser = 1000,
			Channels = channels => channels.UseSftpBandwidthLimiter(SftpHost.OWNER, limiter),
		};
		await using SftpHost host = await SftpHost.StartAsync(Token, settings);
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = await client.CreateAsync("a", Token);

		Assert.Equal(OK, await client.WriteAsync(handle, 0, new byte[100], Token));
		_ = await client.ReadAsync(handle, 40, 1000, Token);
		await client.DisposeAsync();

		while (limiter.Ended == 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}

		Assert.Equal([(SftpHost.USER, new SshSftpBandwidth(null, 1000, 0))], limiter.Opened);
		Assert.Equal([100L, 60L], limiter.Waited);
	}

	private sealed class Recording : ISshSftpBandwidthLimiter, ISshSftpBandwidthSession
	{
		private int _ended;

		public ConcurrentQueue<(string User, SshSftpBandwidth Limits)> Opened { get; } = new();

		public ConcurrentQueue<long> Waited { get; } = new();

		public int Ended => Volatile.Read(ref _ended);

		public ISshSftpBandwidthSession Open(string userName, SshSftpBandwidth limits)
		{
			Opened.Enqueue((userName, limits));

			return this;
		}

		public ValueTask WaitAsync(long bytes, CancellationToken cancellationToken = default)
		{
			Waited.Enqueue(bytes);

			return ValueTask.CompletedTask;
		}

		public void Dispose() => Interlocked.Increment(ref _ended);
	}
}
