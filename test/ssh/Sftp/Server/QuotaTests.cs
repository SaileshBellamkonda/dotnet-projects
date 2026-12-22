// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>
/// The limits on the bytes and files of a user.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class QuotaTests : IDisposable
{
	private const int MEBIBYTE = 1024 * 1024;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public QuotaTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	private static SftpHostSettings Bytes(long limit) => new() { Options = options => options.MaximumBytesPerUser = limit };

	private async Task<(SftpHost Host, SftpClient Client)> StartAsync(SftpHostSettings settings, uint version = 3)
	{
		SftpHost host = await SftpHost.StartAsync(Token, settings);

		return (host, await host.OpenAsync(Token, version));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-020")]
	public async Task WritePastTheByteQuota_FailsAndAddsNothing()
	{
		(SftpHost host, SftpClient client) = await StartAsync(Bytes(MEBIBYTE));
		await using SftpHost owned = host;

		Assert.Equal(FAILURE, await client.UploadAsync("a", new byte[2 * MEBIBYTE], Token));

		Assert.Equal(MEBIBYTE, new FileInfo(host.Local("a")).Length);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-021")]
	public async Task FullQuotaInVersion5_IsQuotaExceeded()
	{
		(SftpHost host, SftpClient client) = await StartAsync(Bytes(10), 5);
		await using SftpHost owned = host;
		byte[] handle = await client.CreateAsync("a", Token);
		Assert.Equal(OK, await client.WriteAsync(handle, 0, new byte[10], Token));

		Assert.Equal(QUOTA_EXCEEDED, await client.WriteAsync(handle, 10, new byte[1], Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-022")]
	public async Task FileBeyondTheFileQuota_IsNotCreated()
	{
		(SftpHost host, SftpClient client) = await StartAsync(new SftpHostSettings { Options = options => options.MaximumFilesPerUser = 3 });
		await using SftpHost owned = host;

		foreach (string name in new[] { "a", "b", "c" })
		{
			Assert.Equal(OK, await client.UploadAsync(name, [1], Token));
		}

		Assert.Equal(FAILURE, (await client.OpenFileAsync("d", FXF_WRITE | FXF_CREAT, Token)).Status);
		Assert.False(File.Exists(host.Local("d")));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-023")]
	public async Task TwoSessionsAtOnce_DoNotPassTheQuota()
	{
		(SftpHost host, SftpClient first) = await StartAsync(Bytes(MEBIBYTE));
		await using SftpHost owned = host;
		SftpClient second = await host.OpenAsync(Token);

		_ = await Task.WhenAll(
			first.UploadAsync("a", new byte[MEBIBYTE], Token),
			second.UploadAsync("b", new byte[MEBIBYTE], Token));

		Assert.InRange(new FileInfo(host.Local("a")).Length + new FileInfo(host.Local("b")).Length, 1, MEBIBYTE);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-024")]
	public async Task SparseWritePastTheQuota_DoesNotExtendTheFile()
	{
		(SftpHost host, SftpClient client) = await StartAsync(Bytes(MEBIBYTE));
		await using SftpHost owned = host;
		byte[] handle = await client.CreateAsync("a", Token);

		Assert.Equal(FAILURE, await client.WriteAsync(handle, 2UL * 1024 * MEBIBYTE, [1], Token));

		Assert.Equal(0, new FileInfo(host.Local("a")).Length);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-025")]
	public async Task SetSizePastTheQuota_KeepsTheSize()
	{
		(SftpHost host, SftpClient client) = await StartAsync(Bytes(MEBIBYTE));
		await using SftpHost owned = host;
		Assert.Equal(OK, await client.UploadAsync("a", [1], Token));

		Assert.Equal(FAILURE, await client.SetAttributesAsync("a", Token, size: 2UL * 1024 * MEBIBYTE));

		Assert.Equal(1, new FileInfo(host.Local("a")).Length);
	}
}
