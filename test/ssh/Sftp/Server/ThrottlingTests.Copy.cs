// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// Copies and checksums that the server makes are held to the same limits as reads and writes.
public sealed partial class ThrottlingTests
{
	private async Task<(SftpHost Host, SftpClient Client)> StartLimitedAsync()
	{
		SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			TimeProvider = _time,
			Options = options => options.MaximumBytesPerSecondPerSession = MEBIBYTE,
		});
		await File.WriteAllBytesAsync(host.Local("a"), new byte[2 * MEBIBYTE], Token);

		return (host, await host.OpenAsync(Token));
	}

	private async Task AssertTakesAsync(Task<SftpReply> request, double seconds, byte expected)
	{
		await AdvanceAsync(TimeSpan.FromSeconds(seconds - 0.3), request);
		Assert.False(request.IsCompleted);
		await AdvanceAsync(TimeSpan.FromSeconds(0.6), request);

		Assert.Equal(expected, (await request).Type);
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-048")]
	[InlineData("check-file-name")]
	[InlineData("check-file-handle")]
	public async Task Checksum_IsHeldToTheLimit(string request)
	{
		(SftpHost host, SftpClient client) = await StartLimitedAsync();
		await using SftpHost owned = host;
		byte[]? handle = request == "check-file-handle" ? (await client.OpenFileAsync("a", FXF_READ, Token)).Handle : null;

		Task<SftpReply> check = client.ExtendedAsync(request, Token, fields =>
		{
			_ = handle is null ? fields.WriteString("a") : fields.WriteString(handle);
			fields.WriteString("sha256").WriteUInt64(0).WriteUInt64(0).WriteUInt32(0);
		});

		await AssertTakesAsync(check, 2, EXTENDED_REPLY);
	}

	// What is read and what is written both count, as when a client copies with reads and writes.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-048")]
	[InlineData("copy-file")]
	[InlineData("copy-data")]
	public async Task Copy_IsHeldToTheLimit(string request)
	{
		(SftpHost host, SftpClient client) = await StartLimitedAsync();
		await using SftpHost owned = host;
		byte[]? source = null;
		byte[]? target = null;

		if (request == "copy-data")
		{
			source = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;
			target = await client.CreateAsync("b", Token);
		}

		Task<SftpReply> copy = client.ExtendedAsync(request, Token, fields =>
		{
			if (source is null)
			{
				fields.WriteString("a").WriteString("b").WriteBoolean(false);
			}
			else
			{
				fields.WriteString(source).WriteUInt64(0).WriteUInt64(0).WriteString(target!).WriteUInt64(0);
			}
		});

		await AssertTakesAsync(copy, 4, STATUS);

		Assert.Equal(OK, (await copy).Status);
		Assert.Equal(2 * MEBIBYTE, new FileInfo(host.Local("b")).Length);
	}
}
