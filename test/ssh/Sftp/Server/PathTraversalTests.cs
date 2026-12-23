// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>
/// That no path, link or name leads out of the root of the built-in file system.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class PathTraversalTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public PathTraversalTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	/// <summary>Starts a server with a file beside its root.</summary>
	private async Task<(SftpHost Host, SftpClient Client, string Secret)> StartAsync(uint version = 3)
	{
		SftpHost host = await SftpHost.StartAsync(Token);
		string secret = Path.Combine(host.Outside, "secret");
		await File.WriteAllTextAsync(secret, "secret", Token);

		return (host, await host.OpenAsync(Token, version), secret);
	}

	// What the disk path of the secret names when the root is virtual. Windows cannot hold a name with a colon.
	private async Task<bool> PlantBelowTheRootAsync(SftpHost host, string secret)
	{
		if (OperatingSystem.IsWindows())
		{
			return false;
		}

		FileInfo planted = new(host.Local(secret.TrimStart('/')));
		planted.Directory?.Create();
		await File.WriteAllTextAsync(planted.FullName, "inside", Token);

		return true;
	}

	// Refused, or the file of that name below the root: never the one outside.
	private async Task AssertStaysInsideAsync(SftpClient client, string path, bool existsInside)
	{
		SftpReply reply = await client.OpenFileAsync(path, FXF_READ, Token);

		if (reply.Type != HANDLE)
		{
			uint[] refusals = existsInside ? [PERMISSION_DENIED] : [PERMISSION_DENIED, NO_SUCH_FILE];
			Assert.Contains(reply.Status, refusals);
			return;
		}

		Assert.True(existsInside);
		Assert.Equal("inside"u8.ToArray(), (await client.ReadAsync(reply.Handle, 0, 16, Token)).Data);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-021")]
	public async Task DotDotAboveTheRoot_IsPermissionDenied()
	{
		(SftpHost host, SftpClient client, string secret) = await StartAsync();
		await using SftpHost owned = host;
		const string PATH = "../../outside/secret";

		Assert.Equal(PERMISSION_DENIED, (await client.OpenFileAsync(PATH, FXF_READ, Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(STAT, PATH, Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(REMOVE, PATH, Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.RequestAsync(RENAME, Token, fields => fields.WriteString(PATH).WriteString("b"))).Status);
		Assert.True(File.Exists(secret));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-022")]
	public async Task LinkToOutside_IsPermissionDenied()
	{
		(SftpHost host, SftpClient client, string secret) = await StartAsync();
		await using SftpHost owned = host;
		File.CreateSymbolicLink(host.Local("link"), secret);

		Assert.Equal(PERMISSION_DENIED, (await client.OpenFileAsync("link", FXF_READ, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-023")]
	public async Task RelativePaths_StartAtHome()
	{
		(SftpHost host, SftpClient client, _) = await StartAsync();
		await using SftpHost owned = host;
		Directory.CreateDirectory(host.Local("a"));

		string home = (await client.PathAsync(REALPATH, "", Token)).Name;

		Assert.Equal("/", home);
		Assert.Equal("/a/b", (await client.PathAsync(REALPATH, "a/b", Token)).Name);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-004")]
	public async Task EveryWayOut_IsRefused()
	{
		(SftpHost host, SftpClient client, string secret) = await StartAsync();
		await using SftpHost owned = host;
		Directory.CreateSymbolicLink(host.Local("out"), host.Outside);

		foreach (string path in new[] { "/../outside/secret", "a/../../outside/secret", "out/secret" })
		{
			Assert.Equal(PERMISSION_DENIED, (await client.OpenFileAsync(path, FXF_READ, Token)).Status);
		}

		bool existsInside = await PlantBelowTheRootAsync(host, secret);

		await AssertStaysInsideAsync(client, secret.Replace('\\', '/'), existsInside);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-005")]
	public async Task LinkTheClientMakes_CannotBeFollowedOut()
	{
		(SftpHost host, SftpClient client, string secret) = await StartAsync();
		await using SftpHost owned = host;
		bool existsInside = await PlantBelowTheRootAsync(host, secret);

		SftpReply absolute = await client.RequestAsync(SYMLINK, Token, fields => fields.WriteString("link").WriteString(secret.Replace('\\', '/')));
		SftpReply relative = await client.RequestAsync(SYMLINK, Token, fields => fields.WriteString("up").WriteString("../outside/secret"));

		Assert.Equal(OK, relative.Status);
		Assert.Equal(PERMISSION_DENIED, (await client.OpenFileAsync("up", FXF_READ, Token)).Status);

		if (existsInside)
		{
			Assert.Equal(OK, absolute.Status);
		}

		await AssertStaysInsideAsync(client, "link", existsInside);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-006")]
	public async Task FolderSwappedForALink_NeverOpensAnOutsideFile()
	{
		(SftpHost host, SftpClient client, _) = await StartAsync();
		await using SftpHost owned = host;
		string folder = host.Local("d");
		string aside = host.Local("aside");
		Directory.CreateDirectory(folder);
		await File.WriteAllTextAsync(Path.Combine(folder, "secret"), "inside", Token);
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task swapping = Task.Run(() =>
		{
			while (!stop.IsCancellationRequested)
			{
				Directory.Move(folder, aside);
				Directory.CreateSymbolicLink(folder, host.Outside);
				Directory.Delete(folder);
				Directory.Move(aside, folder);
			}
		}, Token);

		for (int attempt = 0; attempt < 500; attempt++)
		{
			SftpReply reply = await client.OpenFileAsync("d/secret", FXF_READ, Token);

			if (reply.Type == HANDLE)
			{
				SftpReply data = await client.ReadAsync(reply.Handle, 0, 16, Token);
				Assert.Equal("inside"u8.ToArray(), data.Data);
				_ = await client.HandleAsync(CLOSE, reply.Handle, Token);
			}
		}

		await stop.CancelAsync();
		await swapping;
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-007")]
	[Trait("Case", "TC-SFTPSRV-008")]
	[InlineData("CON")]
	[InlineData("nul.txt")]
	[InlineData("COM1")]
	[InlineData("a:b")]
	[InlineData("a\\b")]
	[InlineData("a.")]
	[InlineData("a ")]
	public async Task NamesThatWindowsReadsOtherwise_AreRefusedThere(string name)
	{
		(SftpHost host, SftpClient client, _) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipUnless(OperatingSystem.IsWindows(), "The case is about Windows names.");

		SftpReply reply = await client.OpenFileAsync(name, FXF_WRITE | FXF_CREAT, Token);

		Assert.Equal(PERMISSION_DENIED, reply.Status);
	}

	// Split at "/" alone, such a target is one name; Windows reads it as several.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-007")]
	[InlineData("/a\\..\\..\\x")]
	[InlineData("/C:/x")]
	public async Task LinkTargetThatWindowsReadsOtherwise_IsRefusedThere(string target)
	{
		(SftpHost host, SftpClient client, _) = await StartAsync(6);
		await using SftpHost owned = host;
		Assert.SkipUnless(OperatingSystem.IsWindows(), "The case is about Windows names.");

		SftpReply reply = await client.RequestAsync(LINK, Token, fields => fields.WriteString("l").WriteString(target).WriteByte(1));

		Assert.Equal(PERMISSION_DENIED, reply.Status);
		Assert.Empty(Directory.EnumerateFileSystemEntries(host.Root));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-010")]
	public async Task NulInAName_IsABadMessage()
	{
		(SftpHost host, SftpClient client, _) = await StartAsync();
		await using SftpHost owned = host;

		Assert.Equal(BAD_MESSAGE, (await client.OpenFileAsync("a\0b", FXF_WRITE | FXF_CREAT, Token)).Status);
		Assert.Empty(Directory.EnumerateFileSystemEntries(host.Root));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-035")]
	public async Task NoFollowOnALink_IsALinkLoop()
	{
		(SftpHost host, SftpClient client, _) = await StartAsync(6);
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);
		File.CreateSymbolicLink(host.Local("link"), "a");

		SftpReply reply = await client.OpenFileAsync("link", ACE_READ_DATA, OPEN_EXISTING | NOFOLLOW, Token);

		Assert.Equal(LINK_LOOP, reply.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-038")]
	public async Task RealpathWithoutCheck_LeavesLinksUnresolved()
	{
		(SftpHost host, SftpClient client, _) = await StartAsync(6);
		await using SftpHost owned = host;
		Directory.CreateDirectory(host.Local("d"));
		Directory.CreateSymbolicLink(host.Local("link"), "d");

		SftpReply reply = await client.RequestAsync(REALPATH, Token, fields => fields.WriteString("link/missing").WriteByte(1));

		Assert.Equal("/link/missing", reply.Name);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-039")]
	public async Task NameFromRealpathWithoutCheck_DoesNotOpenTheWayOut()
	{
		(SftpHost host, SftpClient client, _) = await StartAsync(6);
		await using SftpHost owned = host;

		SftpReply resolved = await client.RequestAsync(REALPATH, Token, fields => fields.WriteString("../../x").WriteByte(1));
		SftpReply opened = await client.OpenFileAsync(resolved.Name, ACE_READ_DATA, OPEN_EXISTING, Token);

		Assert.Equal(PERMISSION_DENIED, opened.Status);
	}
}
