// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>
/// The built-in file system with a folder for each user, added with the builder.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RootPerUserTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly DirectoryInfo _homes = Directory.CreateTempSubdirectory("sftp-homes-");

	public RootPerUserTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_timeout.Dispose();
		_homes.Delete(recursive: true);
	}

	private async Task<SftpClient> OpenAsync(SftpHost host, string user)
	{
		SftpClient client = await host.LogInAsync(Token, user);
		Assert.True(await client.RequestSubsystemAsync(Token));
		_ = await client.InitializeAsync(3, Token);

		return client;
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-049")]
	public async Task EachUser_HasAFolderAndAQuotaOfTheirOwn()
	{
		string first = _homes.CreateSubdirectory("first").FullName;
		string second = _homes.CreateSubdirectory("second").FullName;
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			Options = options => options.MaximumBytesPerUser = 4,
			Channels = channels => channels.UseSftpLocalFileSystem(SftpHost.OWNER, user => user == "first" ? first : second),
		});
		SftpClient one = await OpenAsync(host, "first");
		SftpClient other = await OpenAsync(host, "second");

		Assert.Equal(OK, await one.UploadAsync("a", "full"u8.ToArray(), Token));
		Assert.Equal(OK, await other.UploadAsync("a", "mine"u8.ToArray(), Token));

		Assert.Equal("full", await File.ReadAllTextAsync(Path.Combine(first, "a"), Token));
		Assert.Equal("mine", await File.ReadAllTextAsync(Path.Combine(second, "a"), Token));
		Assert.Empty(Directory.GetFileSystemEntries(host.Root));
	}
}
