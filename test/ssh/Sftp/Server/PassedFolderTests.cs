// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>
/// A path that goes into a folder and backs out of it again with <c>..</c>, which needs leave to look into that folder.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PassedFolderTests : IDisposable
{
	private const string UNIX = "The case needs symbolic links as Unix makes them.";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public PassedFolderTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	private static RecordingPathPolicy DenySecret() => new()
	{
		Denies = request => request.Path == "/secret" || request.Path.StartsWith("/secret/", StringComparison.Ordinal),
	};

	private async Task<(SftpHost Host, SftpClient Client)> StartAsync(RecordingPathPolicy policy)
	{
		SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Policy = policy });
		Directory.CreateDirectory(host.Local("secret/there"));
		Directory.CreateDirectory(host.Local("pub/sub"));
		await File.WriteAllTextAsync(host.Local("secret/file"), "secret", Token);
		await File.WriteAllTextAsync(host.Local("pub/a"), "content", Token);

		return (host, await host.OpenAsync(Token));
	}

	// Every request that takes a path, so that none answers by what is inside the folder.
	private async Task AssertRefusedAsync(SftpClient client, string path)
	{
		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(STAT, path, Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(LSTAT, path, Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.OpenFileAsync(path, FXF_READ, Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(OPENDIR, path, Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(REMOVE, path, Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.RequestAsync(RENAME, Token, fields => fields.WriteString(path).WriteString("pub/b"))).Status);
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-046")]
	[InlineData("secret/../pub/a")]
	[InlineData("secret/there/../../pub/a")]
	[InlineData("secret/nothere/../../pub/a")]
	[InlineData("secret/file/../../pub/a")]
	[InlineData("secret/nothere/..")]
	[InlineData("pub/../secret/../pub/a")]
	[InlineData("pub/sub/../../secret/../pub/a")]
	public async Task ThroughADeniedFolderAndBack_IsPermissionDenied(string path)
	{
		(SftpHost host, SftpClient client) = await StartAsync(DenySecret());
		await using SftpHost owned = host;

		await AssertRefusedAsync(client, path);

		Assert.True(File.Exists(host.Local("pub/a")));
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-046")]
	[InlineData("pub/sub/../a")]
	[InlineData("pub/../pub/a")]
	public async Task ThroughAllowedFoldersAndBack_IsServed(string path)
	{
		(SftpHost host, SftpClient client) = await StartAsync(DenySecret());
		await using SftpHost owned = host;

		Assert.Equal(HANDLE, (await client.OpenFileAsync(path, FXF_READ, Token)).Type);
	}

	// Leave is needed for the folders that are backed out of, not for those above where the path ends.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-046")]
	public async Task FoldersAboveWhereThePathEnds_AreNotAsked()
	{
		RecordingPathPolicy policy = new();
		(SftpHost host, SftpClient client) = await StartAsync(policy);
		await using SftpHost owned = host;

		Assert.Equal(HANDLE, (await client.OpenFileAsync("pub/sub/../a", FXF_READ, Token)).Type);

		Assert.Equal(["ReadAttributes /pub/sub", "Read /pub/a"], policy.Asked);
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-046")]
	[InlineData("secret/there/..")]
	[InlineData("secret/nothere/..")]
	[InlineData("secret/there/../../pub/a")]
	[InlineData("secret/nothere/../../pub/a")]
	[InlineData("/secret/there/../../pub/a")]
	public async Task LinkThatGoesThroughADeniedFolderAndBack_IsPermissionDenied(string target)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), UNIX);
		(SftpHost host, SftpClient client) = await StartAsync(DenySecret());
		await using SftpHost owned = host;
		Assert.Equal(OK, (await client.RequestAsync(SYMLINK, Token, fields => fields.WriteString("link").WriteString(target))).Status);

		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(STAT, "link", Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.OpenFileAsync("link", FXF_READ, Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(OPENDIR, "link", Token)).Status);
	}

	// The link leads out of the denied folder, so that ".." after it does not say where the path went.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-046")]
	public async Task DotDotAfterALinkInADeniedFolder_IsPermissionDenied()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), UNIX);
		(SftpHost host, SftpClient client) = await StartAsync(DenySecret());
		await using SftpHost owned = host;
		Directory.CreateSymbolicLink(host.Local("secret/out"), host.Local("pub/sub"));

		await AssertRefusedAsync(client, "secret/out/../a");
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-047")]
	[InlineData("d/../a", HANDLE)]
	[InlineData("secret/../a", STATUS)]
	[InlineData("secret/nothere/../../a", STATUS)]
	public async Task BackendOfAConsumer_IsAskedAboutTheFoldersOfTheWrittenPath(string path, byte expected)
	{
		MemoryFiles files = new();
		files.Files["/a"] = "content"u8.ToArray();
		files.Folders["/d"] = true;
		files.Folders["/secret"] = true;
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = files, Policy = DenySecret() });
		SftpClient client = await host.OpenAsync(Token);

		SftpReply reply = await client.OpenFileAsync(path, FXF_READ, Token);

		Assert.Equal(expected, reply.Type);

		if (expected == STATUS)
		{
			Assert.Equal(PERMISSION_DENIED, reply.Status);
		}
	}
}
