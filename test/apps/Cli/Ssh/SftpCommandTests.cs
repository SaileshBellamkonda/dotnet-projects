// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Apps.Cli.Ssh.Doubles;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>Host keys and file transfer, against an SFTP server of the libraries on a loopback port.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "A file system holds nothing to release; the server disposes it.")]
public sealed class SftpCommandTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestFolder _folder = new();
	private readonly Loopback _loopback = new();

	public SftpCommandTests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(60));
		Directory.CreateDirectory(Served);
	}

	private CancellationToken Token => _timeout.Token;

	private string KnownHosts => _folder["known_hosts"];

	private string Served => _folder["served"];

	[Fact]
	[Trait("Case", "TC-CLI-009")]
	public async Task UnknownHostKey_EndsTheRun_BeforeAPasswordIsSent()
	{
		await File.WriteAllTextAsync(Path.Combine(Served, "file"), "content", Token);
		await using SftpPeer server = await StartAsync();
		Terminal terminal = new(SftpPeer.PASSWORD);

		int code = await terminal.RunAsync(Token, "sftp", "get", server.Destination, "/file", _folder["file"], "--known-hosts", KnownHosts);

		Assert.Equal(3, code);
		Assert.Contains(server.Fingerprint, terminal.Output + terminal.Errors, StringComparison.Ordinal);
		Assert.False(File.Exists(KnownHosts));
		Assert.False(File.Exists(_folder["file"]));
		Assert.Empty(terminal.Prompts);
		Assert.Equal(0, server.PasswordAttempts);
	}

	[Fact]
	[Trait("Case", "TC-CLI-010")]
	public async Task AddHost_WithTheExpectedFingerprint_StoresTheKey()
	{
		await using SftpPeer server = await StartAsync();

		int code = await AddHostAsync(server, server.Fingerprint);

		Assert.Equal(0, code);
		Assert.NotEmpty(await File.ReadAllTextAsync(KnownHosts, Token));
	}

	[Fact]
	[Trait("Case", "TC-CLI-010")]
	public async Task AddHost_WithAnotherFingerprint_StoresNothing()
	{
		await using SftpPeer server = await StartAsync();

		int code = await AddHostAsync(server, TestKeys.Fingerprint("another key"u8));

		Assert.Equal(3, code);
		Assert.False(File.Exists(KnownHosts));
	}

	[Theory]
	[InlineData(null, 3)]
	[InlineData("--accept-new", 2)]
	[InlineData("--insecure", 2)]
	[InlineData("--no-host-key-check", 2)]
	[Trait("Case", "TC-CLI-011")]
	public async Task ChangedHostKey_CannotBeSkipped(string? option, int expected)
	{
		await File.WriteAllTextAsync(Path.Combine(Served, "file"), "content", Token);

		await using (SftpPeer first = await StartAsync())
		{
			Assert.Equal(0, await AddHostAsync(first, first.Fingerprint));
		}

		byte[] stored = await File.ReadAllBytesAsync(KnownHosts, Token);
		await using SftpPeer second = await StartAsync();
		Terminal terminal = new(SftpPeer.PASSWORD);
		string[] command = ["sftp", "get", second.Destination, "/file", _folder["file"], "--known-hosts", KnownHosts];

		int code = await terminal.RunAsync(Token, option is null ? command : [.. command, option]);

		Assert.Equal(expected, code);

		if (option is null)
		{
			Assert.Contains("changed", terminal.Errors, StringComparison.OrdinalIgnoreCase);
		}

		Assert.False(File.Exists(_folder["file"]));
		Assert.Equal(stored, await File.ReadAllBytesAsync(KnownHosts, Token));
		Assert.Equal(0, second.PasswordAttempts);
	}

	[Fact]
	[Trait("Case", "TC-CLI-012")]
	public async Task WrongPassword_IsAnAuthenticationFailure_AndIsNotPrinted()
	{
		await using SftpPeer server = await StartTrustedAsync();
		Terminal terminal = new("canary-wrong-7718");

		int code = await terminal.RunAsync(Token, "sftp", "ls", server.Destination, "/", "--known-hosts", KnownHosts, "--verbose");

		Assert.Equal(4, code);
		Assert.True(server.PasswordAttempts > 0, "No password reached the server.");
		Assert.DoesNotContain("canary", terminal.Output + terminal.Errors, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-CLI-013")]
	public async Task UploadAndDownload_GiveTheSameBytes()
	{
		byte[] content = RandomNumberGenerator.GetBytes(10 * 1024 * 1024);
		await File.WriteAllBytesAsync(_folder["up"], content, Token);
		await using SftpPeer server = await StartTrustedAsync();

		int up = await TransferAsync("put", server, _folder["up"], "/stored");
		int down = await TransferAsync("get", server, "/stored", _folder["down"]);

		Assert.Equal((0, 0), (up, down));
		Assert.Equal(SHA256.HashData(content), SHA256.HashData(await File.ReadAllBytesAsync(_folder["down"], Token)));
	}

	[Fact]
	[Trait("Case", "TC-CLI-013")]
	public async Task FolderDownload_WithAnEncryptedIdentity_GivesEveryFile()
	{
		const string PASSPHRASE = "canary-passphrase-2208";
		Directory.CreateDirectory(Path.Combine(Served, "tree", "inner"));
		await File.WriteAllTextAsync(Path.Combine(Served, "tree", "a"), "first", Token);
		await File.WriteAllTextAsync(Path.Combine(Served, "tree", "inner", "b"), "second", Token);
		Assert.Equal(0, await new Terminal(PASSPHRASE).RunAsync(Token, "keygen", "--out", _folder["key"]));
		await using SftpPeer server = await StartTrustedAsync();
		server.Accept(TestKeys.ReadPublicKeyFile(_folder["key.pub"]));
		Terminal terminal = new(PASSPHRASE);

		int code = await terminal.RunAsync(
			Token, "sftp", "get", server.Destination, "/tree", _folder["down"], "--recursive", "--identity", _folder["key"], "--known-hosts", KnownHosts);

		Assert.Equal(0, code);
		Assert.Equal("first", await File.ReadAllTextAsync(Path.Combine(_folder["down"], "a"), Token));
		Assert.Equal("second", await File.ReadAllTextAsync(Path.Combine(_folder["down"], "inner", "b"), Token));
		Assert.Equal(0, server.PasswordAttempts);
	}

	[Theory]
	[InlineData("get")]
	[InlineData("put")]
	[Trait("Case", "TC-CLI-014")]
	public async Task ExistingDestination_IsReplaced_WhenAsked(string direction)
	{
		string remote = Path.Combine(Served, "file");
		string local = _folder["file"];
		await File.WriteAllTextAsync(remote, "remote", Token);
		await File.WriteAllTextAsync(local, "local", Token);
		await using SftpPeer server = await StartTrustedAsync();
		string[] paths = direction == "get" ? ["/file", local] : [local, "/file"];

		int code = await new Terminal(SftpPeer.PASSWORD).RunAsync(
			Token, ["sftp", direction, server.Destination, .. paths, "--overwrite", "--known-hosts", KnownHosts]);

		Assert.Equal(0, code);
		Assert.Equal(await File.ReadAllTextAsync(local, Token), await File.ReadAllTextAsync(remote, Token));
		Assert.Equal(direction == "get" ? "remote" : "local", await File.ReadAllTextAsync(local, Token));
		Assert.Equal([remote], Directory.GetFiles(Served));
	}

	[Theory]
	[InlineData("get")]
	[InlineData("put")]
	[Trait("Case", "TC-CLI-014")]
	public async Task ExistingDestination_IsLeftAsItIs(string direction)
	{
		string remote = Path.Combine(Served, "file");
		string local = _folder["file"];
		await File.WriteAllTextAsync(remote, "remote", Token);
		await File.WriteAllTextAsync(local, "local", Token);
		await using SftpPeer server = await StartTrustedAsync();

		int code = direction == "get"
			? await TransferAsync("get", server, "/file", local)
			: await TransferAsync("put", server, local, "/file");

		Assert.Equal(1, code);
		Assert.Equal("remote", await File.ReadAllTextAsync(remote, Token));
		Assert.Equal("local", await File.ReadAllTextAsync(local, Token));
	}

	[Fact]
	[Trait("Case", "TC-CLI-015")]
	public async Task NamesThatLeaveTheFolder_AreReported_AndNothingIsWrittenThere()
	{
		NamedFiles files = new("../evil", "/etc/passwd", "a\\..\\b", "C:\\x");
		await using SftpPeer server = await StartTrustedAsync(files);
		Terminal terminal = new(SftpPeer.PASSWORD);

		int code = await terminal.RunAsync(
			Token, "sftp", "get", server.Destination, NamedFiles.FOLDER, _folder["down"], "--recursive", "--known-hosts", KnownHosts);

		Assert.Equal(1, code);

		foreach (string part in (string[])["evil", "passwd", "..", "C:"])
		{
			Assert.Contains(part, terminal.Errors, StringComparison.Ordinal);
		}

		// The known hosts store keeps a lock file beside itself.
		Assert.All(_folder.Files, file => Assert.StartsWith(KnownHosts, file, StringComparison.Ordinal));
		Assert.False(File.Exists(Path.Combine(_folder.Root, "..", "evil")));
	}

	[Fact]
	[Trait("Case", "TC-CLI-016")]
	public async Task NameWithControlCharacters_IsPrintedEscaped_OnOneLine()
	{
		await using SftpPeer server = await StartTrustedAsync(new NamedFiles("bad\u001b[2J\nname"));
		Terminal terminal = new(SftpPeer.PASSWORD);

		int code = await terminal.RunAsync(Token, "sftp", "ls", server.Destination, NamedFiles.FOLDER, "--known-hosts", KnownHosts);

		Assert.Equal(0, code);
		Assert.DoesNotContain('\u001b', terminal.Output);
		string line = Assert.Single(terminal.Output.Split('\n'), static line => line.Contains("bad", StringComparison.Ordinal));
		Assert.Contains("name", line, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-CLI-016")]
	public async Task NameWithInvisibleCharactersAbove16Bits_IsPrintedEscaped()
	{
		await using SftpPeer server = await StartTrustedAsync(new NamedFiles("tag\U000E0041\U000E0002name\U0001F600"));
		Terminal terminal = new(SftpPeer.PASSWORD);

		int code = await terminal.RunAsync(Token, "sftp", "ls", server.Destination, NamedFiles.FOLDER, "--known-hosts", KnownHosts);

		Assert.Equal(0, code);
		Assert.Contains("tag\\U000e0041\\U000e0002name\U0001F600", terminal.Output, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-CLI-029")]
	public async Task IdentityThatOthersCanWrite_IsRefused()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no file modes to judge.");
		TestKeys.Write(_folder["identity"]);
#pragma warning disable CA1416 // Skipped on Windows above.
		File.SetUnixFileMode(_folder["identity"], UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherWrite);
#pragma warning restore CA1416
		await using SftpPeer server = await StartTrustedAsync();
		Terminal terminal = new();

		int code = await terminal.RunAsync(
			Token, "sftp", "ls", server.Destination, "/", "--identity", _folder["identity"], "--known-hosts", KnownHosts);

		Assert.Equal(1, code);
		Assert.Contains("written by", terminal.Errors, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(UnixFileMode.GroupRead)]
	[InlineData(UnixFileMode.OtherRead)]
	[Trait("Case", "TC-CLI-030")]
	public async Task IdentityThatOthersCanRead_IsRefused(UnixFileMode right)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no file modes to judge.");
		TestKeys.Write(_folder["identity"]);
#pragma warning disable CA1416 // Skipped on Windows above.
		File.SetUnixFileMode(_folder["identity"], UnixFileMode.UserRead | UnixFileMode.UserWrite | right);
#pragma warning restore CA1416
		await using SftpPeer server = await StartTrustedAsync();
		Terminal terminal = new();

		int code = await terminal.RunAsync(
			Token, "sftp", "ls", server.Destination, "/", "--identity", _folder["identity"], "--known-hosts", KnownHosts);

		Assert.Equal(1, code);
		Assert.Contains("read or written by", terminal.Errors, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-CLI-017")]
	public async Task CutDownload_LeavesNoFileUnderTheFinalName()
	{
		await File.WriteAllBytesAsync(Path.Combine(Served, "large"), RandomNumberGenerator.GetBytes(8 * 1024 * 1024), Token);
		await using SftpPeer server = await StartTrustedAsync();
		_loopback.CutAfter = 1024 * 1024;

		int code = await TransferAsync("get", server, "/large", _folder["large"]);

		Assert.Equal(3, code);
		Assert.False(File.Exists(_folder["large"]));
	}

	[Fact]
	[Trait("Case", "TC-CLI-018")]
	public async Task MissingRemoteFile_FailsWithTheStatus()
	{
		await using SftpPeer server = await StartTrustedAsync();
		Terminal terminal = new(SftpPeer.PASSWORD);

		int code = await terminal.RunAsync(Token, "sftp", "get", server.Destination, "/absent", _folder["absent"], "--known-hosts", KnownHosts);

		Assert.Equal(1, code);
		Assert.Contains("NoSuchFile", terminal.Errors, StringComparison.Ordinal);
		Assert.False(File.Exists(_folder["absent"]));
	}

	[Fact]
	[Trait("Case", "TC-CLI-025")]
	public async Task Canaries_AppearInNoOutputAndNoFile()
	{
		const string PASSWORD = "canary-password-3309";
		const string PASSPHRASE = "canary-passphrase-6614";
		await File.WriteAllTextAsync(Path.Combine(Served, "file"), "content", Token);
		await using SftpPeer server = await SftpPeer.StartAsync(_loopback, Token, Served, password: PASSWORD);
		Assert.Equal(0, await AddHostAsync(server, server.Fingerprint));

		Terminal made = new(PASSPHRASE);
		Terminal refused = new(PASSPHRASE);
		Terminal copied = new(PASSWORD);
		Terminal missing = new(PASSWORD);
		Terminal rejected = new("canary-wrong-1187");
		string[] get = ["sftp", "get", server.Destination, "/file", _folder["copy"], "--known-hosts", KnownHosts, "--verbose"];

		int[] codes =
		[
			await made.RunAsync(Token, "keygen", "--out", _folder["key"], "--verbose"),
			await refused.RunAsync(Token, "keygen", "--out", _folder["key"], "--verbose"),
			await copied.RunAsync(Token, get),
			await missing.RunAsync(Token, "sftp", "get", server.Destination, "/absent", _folder["absent"], "--known-hosts", KnownHosts, "--verbose"),
			await rejected.RunAsync(Token, "sftp", "ls", server.Destination, "/", "--known-hosts", KnownHosts, "--verbose"),
		];

		Assert.Equal([0, 1, 0, 1, 4], codes);

		foreach (Terminal terminal in (Terminal[])[made, refused, copied, missing, rejected])
		{
			Assert.DoesNotContain("canary", terminal.Output + terminal.Errors, StringComparison.Ordinal);
		}

		foreach (string file in _folder.Files)
		{
			Assert.DoesNotContain("canary", Encoding.Latin1.GetString(await File.ReadAllBytesAsync(file, Token)), StringComparison.Ordinal);
		}
	}

	public void Dispose()
	{
		_loopback.Dispose();
		_folder.Dispose();
		_timeout.Dispose();
	}

	private Task<SftpPeer> StartAsync(NamedFiles? files = null) =>
		SftpPeer.StartAsync(_loopback, Token, files is null ? Served : null, files);

	/// <summary>Starts a server and records its host key with the tool.</summary>
	private async Task<SftpPeer> StartTrustedAsync(NamedFiles? files = null)
	{
		SftpPeer server = await StartAsync(files);
		Assert.Equal(0, await AddHostAsync(server, server.Fingerprint));

		return server;
	}

	private Task<int> AddHostAsync(SftpPeer server, string fingerprint) =>
		new Terminal().RunAsync(Token, "add-host", $"127.0.0.1:{server.Port}", "--fingerprint", fingerprint, "--known-hosts", KnownHosts);

	private Task<int> TransferAsync(string direction, SftpPeer server, string from, string to) =>
		new Terminal(SftpPeer.PASSWORD).RunAsync(Token, "sftp", direction, server.Destination, from, to, "--known-hosts", KnownHosts);
}
