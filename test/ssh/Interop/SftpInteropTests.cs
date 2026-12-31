// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.Cryptography;

using GoldBull.Ssh.Interop.OpenSsh;
using GoldBull.Ssh.Interop.Peers;

namespace GoldBull.Ssh.Interop;

/// <summary>
/// SFTP version 3 against OpenSSH in both directions: our client with their <c>internal-sftp</c>, and their <c>sftp</c>
/// and <c>scp</c> with our server.
/// </summary>
/// <remarks>
/// <para>
/// Their server works in the home directory of the user, so each test of our client works in a directory of its own
/// there. Our server serves a temporary folder of this machine, which the test then reads directly.
/// </para>
/// <para>
/// Neither side of ours has an extension under a private name: what needs one is refused, and the cases say so.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02; draft-ietf-secsh-filexfer-extensions-00.
/// </para>
/// </remarks>
[Collection(nameof(OpenSshServerCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SftpInteropTests : IAsyncLifetime
{
	// Many requests and many windows.
	private const int LARGE = 8 * 1024 * 1024;

	private readonly OpenSshServerFixture _server;
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly string _directory = $"sftp-{Guid.NewGuid():N}";
	private OurClient? _client;
	private ISshConnection? _connection;
	private ISshSftpClient? _sftp;
	private DirectoryInfo? _served;
	private OurServer? _ourServer;

	public SftpInteropTests(OpenSshServerFixture server)
	{
		ArgumentNullException.ThrowIfNull(server);
		_server = server;
		_ = server.RequireContainer();
		_timeout.CancelAfter(TimeSpan.FromMinutes(2));
	}

	private CancellationToken Token => _timeout.Token;

	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	public async ValueTask DisposeAsync()
	{
		if (_sftp is not null)
		{
			await _sftp.DisposeAsync();
		}

		if (_connection is not null)
		{
			await _connection.DisposeAsync();
		}

		if (_client is not null)
		{
			await _client.DisposeAsync();
		}

		if (_ourServer is not null)
		{
			await _ourServer.DisposeAsync();
		}

		_served?.Delete(recursive: true);
		_timeout.Dispose();
	}

	// Version 3 is what both ends have, and a relative path starts in the home directory (filexfer-02 sections 4 and 6.11).
	[Fact]
	public async Task OurClient_VersionAndHome()
	{
		ISshSftpClient sftp = await OpenAsync();

		Assert.Equal(3, sftp.Version);
		Assert.Equal("/config", await sftp.GetRealPathAsync(".", Token));
	}

	// A file goes up and comes back unchanged, and their side sees the same bytes (filexfer-02 sections 6.3 and 6.4).
	[Fact]
	public async Task OurClient_UploadAndDownload()
	{
		ISshSftpClient sftp = await OpenAsync();
		byte[] data = RandomNumberGenerator.GetBytes(LARGE);

		await sftp.UploadAsync(new MemoryStream(data), $"{_directory}/file", cancellationToken: Token);
		using MemoryStream back = new();
		await sftp.DownloadAsync($"{_directory}/file", back, cancellationToken: Token);

		Assert.True(data.AsSpan().SequenceEqual(back.ToArray()), "The file came back changed.");
		Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(data)), (await TheirsAsync($"sha256sum {_directory}/file")).Split(' ')[0]);
		Assert.Equal((ulong)LARGE, (await sftp.GetAttributesAsync($"{_directory}/file", followFinalLink: true, Token)).Size);
	}

	// Listing, renaming and removing (filexfer-02 sections 6.5, 6.6 and 6.7). A rename fails when the new name exists
	// (section 6.5), and version 3 has no flag that would change that, so our client refuses to be asked for it.
	[Fact]
	public async Task OurClient_DirectoryOperations()
	{
		ISshSftpClient sftp = await OpenAsync();
		await sftp.UploadAsync(new MemoryStream("one"u8.ToArray()), $"{_directory}/one", cancellationToken: Token);
		await sftp.UploadAsync(new MemoryStream("two"u8.ToArray()), $"{_directory}/two", cancellationToken: Token);
		await sftp.CreateDirectoryAsync($"{_directory}/inner", new SshSftpAttributes(), Token);

		Assert.Equal(["inner", "one", "two"], await NamesAsync(_directory));

		await Assert.ThrowsAsync<SshSftpException>(() => sftp.RenameAsync($"{_directory}/one", $"{_directory}/two", cancellationToken: Token).AsTask());
		await Assert.ThrowsAsync<SshSftpException>(
			() => sftp.RenameAsync($"{_directory}/one", $"{_directory}/two", SshSftpRenameOptions.Overwrite, Token).AsTask());
		Assert.Equal("two", await TheirsAsync($"cat {_directory}/two"));

		await sftp.RenameAsync($"{_directory}/one", $"{_directory}/inner/moved", cancellationToken: Token);
		Assert.Equal("one", await TheirsAsync($"cat {_directory}/inner/moved"));
		await sftp.RemoveFileAsync($"{_directory}/inner/moved", Token);
		await sftp.RemoveFileAsync($"{_directory}/two", Token);
		await sftp.RemoveDirectoryAsync($"{_directory}/inner", Token);

		Assert.Empty(await NamesAsync(_directory));
		await Assert.ThrowsAsync<SshSftpException>(() => sftp.GetAttributesAsync($"{_directory}/two", followFinalLink: true, Token).AsTask());
	}

	// Permissions and times are set as asked, as their side sees them (filexfer-02 sections 5 and 6.9).
	[Fact]
	public async Task OurClient_Attributes()
	{
		ISshSftpClient sftp = await OpenAsync();
		await sftp.UploadAsync(new MemoryStream("x"u8.ToArray()), $"{_directory}/file", cancellationToken: Token);
		DateTimeOffset when = DateTimeOffset.FromUnixTimeSeconds(1_600_000_000);

		await sftp.SetAttributesAsync(
			$"{_directory}/file",
			new SshSftpAttributes { Permissions = Convert.ToUInt32("600", 8), AccessTime = when, ModifyTime = when },
			Token);

		Assert.Equal("600 1600000000", (await TheirsAsync($"stat -c '%a %Y' {_directory}/file")).Trim());
		SshSftpAttributes read = await sftp.GetAttributesAsync($"{_directory}/file", followFinalLink: true, Token);
		Assert.Equal(when, read.ModifyTime);
		Assert.Equal(Convert.ToUInt32("600", 8), read.Permissions & Convert.ToUInt32("777", 8));
	}

	// A link made by their side reads back and is followed or not as asked (filexfer-02 sections 6.8 and 6.10).
	[Fact]
	public async Task OurClient_ReadsTheirSymbolicLink()
	{
		ISshSftpClient sftp = await OpenAsync();
		_ = await TheirsAsync($"printf 12345 > {_directory}/target && ln -s target {_directory}/link");

		Assert.Equal("target", await sftp.ReadLinkAsync($"{_directory}/link", Token));
		Assert.Equal(SshSftpFileType.SymbolicLink, (await sftp.GetAttributesAsync($"{_directory}/link", followFinalLink: false, Token)).Type);
		Assert.Equal(5ul, (await sftp.GetAttributesAsync($"{_directory}/link", followFinalLink: true, Token)).Size);
	}

	// SSH_FXP_SYMLINK carries the link path and then the target path (filexfer-02 section 6.10). Peers may differ from the
	// printed order (SFT-G6 of the SFTP specification notes), and this one does: this case and TheirClient_SymbolicLink
	// run with the two paths swapped.
	[Fact]
	public async Task OurClient_CreatesASymbolicLink()
	{
		ISshSftpClient sftp = await OpenAsync(new SshSftpClientOptions { Enabled = true, SwapSymbolicLinkPaths = true });
		await sftp.UploadAsync(new MemoryStream("x"u8.ToArray()), $"{_directory}/target", cancellationToken: Token);

		await sftp.CreateSymbolicLinkAsync($"{_directory}/link", "target", Token);

		Assert.Equal("target", (await TheirsAsync($"readlink {_directory}/link")).Trim());
	}

	// Their server announces none of copy-file (extensions draft section 6), space-available or, on version 3, a way to
	// make a hard link (SSH_FXP_LINK is version 6): our client fails each one, and nothing changes there.
	[Fact]
	public async Task OurClient_WhatTheirServerLacks()
	{
		ISshSftpClient sftp = await OpenAsync();
		await sftp.UploadAsync(new MemoryStream("kept"u8.ToArray()), $"{_directory}/file", cancellationToken: Token);

		await Assert.ThrowsAsync<SshSftpException>(() => sftp.CopyFileAsync($"{_directory}/file", $"{_directory}/copy", cancellationToken: Token).AsTask());
		await Assert.ThrowsAsync<SshSftpException>(() => sftp.CreateHardLinkAsync($"{_directory}/hard", $"{_directory}/file", Token).AsTask());
		await Assert.ThrowsAsync<SshSftpException>(() => sftp.GetSpaceAsync(_directory, Token).AsTask());

		Assert.Equal(["file"], await NamesAsync(_directory));
	}

	// A tree goes up and comes back (filexfer-02 sections 6.3 to 6.7).
	[Fact]
	public async Task OurClient_DirectoryTransfer()
	{
		ISshSftpClient sftp = await OpenAsync();
		_served = System.IO.Directory.CreateTempSubdirectory("ssh-interop-");
		string up = _served.CreateSubdirectory("up").FullName;
		System.IO.Directory.CreateDirectory(Path.Combine(up, "nested"));
		await File.WriteAllBytesAsync(Path.Combine(up, "nested", "data"), RandomNumberGenerator.GetBytes(100_000), Token);
		await File.WriteAllTextAsync(Path.Combine(up, "top"), "top", Token);
		string down = Path.Combine(_served.FullName, "down");

		await sftp.UploadDirectoryAsync(up, $"{_directory}/tree", cancellationToken: Token);
		await sftp.DownloadDirectoryAsync($"{_directory}/tree", down, cancellationToken: Token);

		Assert.Equal(
			await File.ReadAllBytesAsync(Path.Combine(up, "nested", "data"), Token),
			await File.ReadAllBytesAsync(Path.Combine(down, "nested", "data"), Token));
		Assert.Equal("top", await File.ReadAllTextAsync(Path.Combine(down, "top"), Token));
	}

	// Their sftp puts, lists, renames, changes and removes on our server, and gets the same bytes back.
	[Fact]
	[SupportedOSPlatform("linux")]
	public async Task TheirClient_Sftp()
	{
		OpenSshClient client = await StartOurServerAsync();

		(string output, long exitCode, string error) = await client.RunAsync(
			$"head -c {LARGE} /dev/urandom > big && printf small > small"
				+ " && printf '%s\\n' 'mkdir folder' 'put big folder/big' 'put small folder/small' 'rename folder/small folder/renamed'"
				+ " 'chmod 600 folder/renamed' 'ls -1 folder' 'get folder/big back' 'put small gone' 'rm gone' 'mkdir empty' 'rmdir empty' > batch"
				+ $" && {client.Sftp("batch")} && cmp big back && echo same",
			Token);

		OpenSshClient.AssertSucceeded(exitCode, error);
		Assert.Contains("folder/renamed", output, StringComparison.Ordinal);
		Assert.EndsWith("same\n", output, StringComparison.Ordinal);
		Assert.Equal("small", await File.ReadAllTextAsync(Served("folder", "renamed"), Token));
		// Windows has no Unix permission bits for the file our server made.
		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Served("folder", "renamed")));
		}

		Assert.False(File.Exists(Served("gone")));
		Assert.False(System.IO.Directory.Exists(Served("empty")));
	}

	// Their sftp against our server, with the paths swapped as OurClient_CreatesASymbolicLink does.
	[Fact]
	public async Task TheirClient_SymbolicLink()
	{
		Assert.SkipUnless(CanMakeSymbolicLinks(), "Making a symbolic link needs a privilege on this machine.");

		OpenSshClient client = await StartOurServerAsync(static options => options.SwapSymbolicLinkPaths = true);

		(_, long exitCode, string error) = await client.RunAsync(
			$"printf x > target && printf '%s\\n' 'put target target' 'ln -s target link' > batch && {client.Sftp("batch")}",
			Token);

		OpenSshClient.AssertSucceeded(exitCode, error);
		Assert.Equal("target", new FileInfo(Served("link")).LinkTarget);
	}

	// Windows lets an elevated process or a machine in developer mode make them, and no other.
	private static bool CanMakeSymbolicLinks()
	{
		string folder = System.IO.Directory.CreateTempSubdirectory("ssh-interop-link-").FullName;
		try
		{
			_ = File.CreateSymbolicLink(Path.Combine(folder, "link"), "target");

			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return false;
		}
		finally
		{
			System.IO.Directory.Delete(folder, recursive: true);
		}
	}

	// Their sftp asks for a hard link and for the size of the file system through extensions under private names, which our
	// server does not announce (filexfer-02 section 4): each command fails and the server does nothing.
	[Theory]
	[InlineData("ln file hard")]
	[InlineData("df")]
	public async Task TheirClient_PrivateExtensions(string command)
	{
		OpenSshClient client = await StartOurServerAsync();

		(_, long exitCode, _) = await client.RunAsync(
			$"printf linked > file && printf '%s\\n' 'put file file' '{command}' > batch && {client.Sftp("batch")}",
			Token);

		Assert.NotEqual(0, exitCode);
		Assert.Equal("linked", await File.ReadAllTextAsync(Served("file"), Token));
		Assert.False(File.Exists(Served("hard")));
	}

	// Their scp, which speaks SFTP, copies a tree both ways. It takes the outcome from the exit status of the session, which
	// a server is to return before it closes the channel (RFC 4254 section 6.10).
	[Fact]
	public async Task TheirClient_Scp()
	{
		OpenSshClient client = await StartOurServerAsync();

		(string output, long exitCode, string error) = await client.RunAsync(
			"mkdir -p tree/nested && head -c 1048576 /dev/urandom > tree/nested/data"
				+ $" && {client.Scp("-r tree remote:copied")} && {client.Scp("-r remote:copied back")} && cmp tree/nested/data back/nested/data && echo same",
			Token);

		OpenSshClient.AssertSucceeded(exitCode, error);
		Assert.Equal("same\n", output);
		Assert.Equal(1048576, new FileInfo(Served("copied", "nested", "data")).Length);
	}

	// Opens our SFTP client on their server, in a new directory of this test.
	private async Task<ISshSftpClient> OpenAsync(SshSftpClientOptions? options = null)
	{
		_client = new OurClient(_server);
		_connection = await _client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);
		_sftp = await new SshSftpClientFactory(options ?? new SshSftpClientOptions { Enabled = true }).OpenAsync(_connection, Token);
		await _sftp.CreateDirectoryAsync(_directory, new SshSftpAttributes(), Token);

		return _sftp;
	}

	private async Task<OpenSshClient> StartOurServerAsync(Action<SshSftpServerOptions>? settings = null)
	{
		_served = System.IO.Directory.CreateTempSubdirectory("ssh-interop-");
		string root = _served.FullName;
		_ourServer = await OurServer.StartAsync(
			builder => builder.ConfigureChannels(channels => channels
				.AddSftpServer(InteropAlgorithms.OWNER, options =>
				{
					options.Enabled = true;
					settings?.Invoke(options);
				})
				.UseSftpLocalFileSystem(InteropAlgorithms.OWNER, root)),
			Token);

		return await OpenSshClient.CreateAsync(_server, _ourServer, Token);
	}

	private string Served(params string[] parts) => Path.Combine([_served!.FullName, .. parts]);

	private async Task<List<string>> NamesAsync(string path)
	{
		List<string> names = [];

		await foreach (SshSftpEntry entry in _sftp!.ReadDirectoryAsync(path, Token))
		{
			if (entry.Name is not ("." or ".."))
			{
				names.Add(entry.Name);
			}
		}

		names.Sort(StringComparer.Ordinal);

		return names;
	}

	// Runs a script in the home directory of the user on their side.
	private async Task<string> TheirsAsync(string script)
	{
		ExecResult result = await _server.RunAsync($"cd /config && {script}", Token);
		Assert.True(result.ExitCode == 0, result.Stderr);

		return result.Stdout;
	}
}
