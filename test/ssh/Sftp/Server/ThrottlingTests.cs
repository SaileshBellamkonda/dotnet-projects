// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>
/// The bandwidth limits, which delay and never fail.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ThrottlingTests : IDisposable
{
	private const int MEBIBYTE = 1024 * 1024;
	private const int CHUNK = 32768;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ManualTimeProvider _time = new();

	public ThrottlingTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	/// <summary>Reads a file of <paramref name="length"/> bytes named <c>a</c> and counts what has arrived.</summary>
	private async Task DownloadAsync(SftpClient client, int length, Action<int> arrived)
	{
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;

		for (int offset = 0; offset < length; offset += CHUNK)
		{
			arrived((await client.ReadAsync(handle, (ulong)offset, CHUNK, Token)).Data.Length);
		}
	}

	/// <summary>Moves the clock in steps of a tenth of a second, giving the server real time to act after each.</summary>
	private async Task AdvanceAsync(TimeSpan by)
	{
		for (TimeSpan done = TimeSpan.Zero; done < by; done += TimeSpan.FromMilliseconds(100))
		{
			_time.Advance(TimeSpan.FromMilliseconds(100));
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-026")]
	public async Task SessionLimit_HoldsTheLastByteBack()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			TimeProvider = _time,
			Options = options => options.MaximumBytesPerSecondPerSession = MEBIBYTE,
		});
		await File.WriteAllBytesAsync(host.Local("a"), new byte[3 * MEBIBYTE], Token);
		SftpClient client = await host.OpenAsync(Token);
		int received = 0;

		Task download = DownloadAsync(client, 3 * MEBIBYTE, bytes => Interlocked.Add(ref received, bytes));
		await AdvanceAsync(TimeSpan.FromSeconds(2.5));

		Assert.InRange(Volatile.Read(ref received), 1, (3 * MEBIBYTE) - 1);
		await AdvanceAsync(TimeSpan.FromSeconds(0.4));
		Assert.False(download.IsCompleted);
		await AdvanceAsync(TimeSpan.FromSeconds(0.6));
		await download;
		Assert.Equal(3 * MEBIBYTE, received);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-027")]
	public async Task UserLimit_IsSharedBySessions()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			TimeProvider = _time,
			Options = options => options.MaximumBytesPerSecondPerUser = MEBIBYTE,
		});
		await File.WriteAllBytesAsync(host.Local("a"), new byte[2 * MEBIBYTE], Token);
		SftpClient first = await host.OpenAsync(Token);
		SftpClient second = await host.OpenAsync(Token);
		int received = 0;

		Task downloads = Task.WhenAll(
			DownloadAsync(first, 2 * MEBIBYTE, bytes => Interlocked.Add(ref received, bytes)),
			DownloadAsync(second, 2 * MEBIBYTE, bytes => Interlocked.Add(ref received, bytes)));
		await AdvanceAsync(TimeSpan.FromSeconds(2));

		Assert.InRange(Volatile.Read(ref received), 1, (2 * MEBIBYTE) + (2 * CHUNK));
		await AdvanceAsync(TimeSpan.FromSeconds(2.5));
		await downloads;
		Assert.Equal(4 * MEBIBYTE, received);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-028")]
	public async Task DefaultSettings_NeitherLimitNorDelay()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { TimeProvider = _time });
		SftpClient client = await host.OpenAsync(Token);

		// The clock never moves, so anything the server delayed would not arrive.
		Assert.Equal(OK, await client.UploadAsync("a", new byte[4 * MEBIBYTE], Token));

		Assert.Equal(4 * MEBIBYTE, new FileInfo(host.Local("a")).Length);
	}
}
