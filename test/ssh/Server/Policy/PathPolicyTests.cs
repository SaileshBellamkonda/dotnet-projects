// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Server.Policy.Doubles;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>Which paths of a file service a user reaches.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class PathPolicyTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public PathPolicyTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Theory]
	[InlineData("/srv/data/../etc/passwd")]
	[InlineData("/srv/data/./../../etc/passwd")]
	[InlineData("/srv/data-other/file")]
	[Trait("Case", "TC-POLICY-014")]
	public async Task PathOutsideTheRuleFolder_IsDenied(string path)
	{
		await using PolicyServer server = await StartReadingDataAsync();
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		await using ISshSftpClient sftp = await peer.SftpAsync(Token);

		await AssertDeniedAsync(sftp, path);
		Assert.Equal("inside", await ReadAsync(sftp, "/srv/data/ok.txt"));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-015")]
	public async Task LinkThatLeavesTheRuleFolder_IsDenied()
	{
		await using PolicyServer server = await StartReadingDataAsync();
		System.IO.Directory.CreateSymbolicLink(Path.Combine(server.Root, "srv", "data", "link"), Path.Combine(server.Root, "etc"));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		await using ISshSftpClient sftp = await peer.SftpAsync(Token);

		await AssertDeniedAsync(sftp, "/srv/data/link/passwd");
		Assert.Equal("inside", await ReadAsync(sftp, "/srv/data/ok.txt"));
	}

	[Theory]
	[InlineData("/SECRET/file")]
	[InlineData("\\secret\\file")]
	[InlineData("/secret./file")]
	[InlineData("/SECRET~1/file")]
	[Trait("Case", "TC-POLICY-016")]
	public async Task OtherWindowsSpellings_OfADeniedFolderAreDenied(string path)
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "The case is about Windows names.");
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(Token, static rules => rules
			.Sessions()
			.Session(SshSessionAccessKind.Subsystem, "sftp")
			.Path("/")
			.Path("/secret", SshAccessRuleEffect.Deny));
		Write(server.Root, "secret", "file", "hidden");
		Write(server.Root, "open", "file", "inside");
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		await using ISshSftpClient sftp = await peer.SftpAsync(Token);

		await AssertDeniedAsync(sftp, path);
		Assert.Equal("inside", await ReadAsync(sftp, "/open/file"));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-017")]
	public async Task FileUploadedIntoTheHomeFolder_DoesNotAddKeys()
	{
		using UserKey owned = new();
		using UserKey added = new();
		DirectoryInfo keys = System.IO.Directory.CreateTempSubdirectory("policy-keys-");

		try
		{
			string storePath = Path.Combine(keys.FullName, "authorized_keys.jsonl");
			SshAuthorizedKeysFile store = new(storePath);
			await store.AddAsync(PolicyServer.USER, new SshAuthorizedKey { Key = owned.PublicKey }, Token);
			await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
				Token,
				static rules => rules.Sessions().Session(SshSessionAccessKind.Subsystem, "sftp").Path("/"),
				builder => builder.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(PolicyServer.OWNER, store)));
			await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
			await using (ISshSftpClient sftp = await peer.SftpAsync(Token))
			{
				string line = $$"""{"user":"{{PolicyServer.USER}}","key":"{{Convert.ToBase64String(added.Blob)}}"}""" + "\n";
				using MemoryStream content = new(Encoding.UTF8.GetBytes(line));
				await sftp.UploadAsync(content, "/authorized_keys.jsonl", cancellationToken: Token);
			}

			Assert.True(File.Exists(Path.Combine(server.Root, "authorized_keys.jsonl")));
			await using PolicyPeer again = await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token);
			Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, await again.PublicKeyAsync(PolicyServer.USER, added, Token));
			Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, await again.PublicKeyAsync(PolicyServer.USER, owned, Token));
		}
		finally
		{
			keys.Delete(recursive: true);
		}
	}

	// A rule without operations is for every one of them. The folder is the one setting that means nothing when unset.
	[Fact]
	[Trait("Case", "TC-POLICY-014")]
	public async Task AllowRuleWithoutOperations_AllowsEveryOneAndOneWithoutAFolderStopsTheStart()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(Token, static rules => rules
			.Sessions()
			.Session(SshSessionAccessKind.Subsystem, "sftp")
			.Path("/"));
		Write(server.Root, "srv", "file", "inside");
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);
		await using ISshSftpClient sftp = await peer.SftpAsync(Token);
		using MemoryStream content = new(Encoding.UTF8.GetBytes("new"));

		Assert.Equal("inside", await ReadAsync(sftp, "/srv/file"));
		await sftp.UploadAsync(content, "/srv/new", cancellationToken: Token);
		await sftp.RemoveFileAsync("/srv/file", Token);

		Assert.Equal("new", await File.ReadAllTextAsync(Path.Combine(server.Root, "srv", "new"), Token));
		Assert.False(File.Exists(Path.Combine(server.Root, "srv", "file")));
		await Assert.ThrowsAsync<OptionsValidationException>(async () =>
		{
			await using PolicyServer unset = await PolicyServer.StartWithRulesAsync(
				Token,
				static rules => rules.Paths.Add(new SshPathAccessRule { Effect = SshAccessRuleEffect.Allow }));
		});
	}

	private async Task<PolicyServer> StartReadingDataAsync()
	{
		PolicyServer server = await PolicyServer.StartWithRulesAsync(Token, static rules => rules
			.Sessions()
			.Session(SshSessionAccessKind.Subsystem, "sftp")
			.Path("/srv/data", operations: [SshPathOperation.Read, SshPathOperation.ReadAttributes]));
		Write(server.Root, "srv/data", "ok.txt", "inside");
		Write(server.Root, "srv/data-other", "file", "outside");
		Write(server.Root, "etc", "passwd", "outside");

		return server;
	}

	private static void Write(string root, string folder, string name, string content)
	{
		DirectoryInfo directory = System.IO.Directory.CreateDirectory(Path.Combine(root, folder));
		File.WriteAllText(Path.Combine(directory.FullName, name), content);
	}

	private async Task AssertDeniedAsync(ISshSftpClient sftp, string path)
	{
		SshSftpTransferException failed = await Assert.ThrowsAsync<SshSftpTransferException>(async () => await sftp.DownloadAsync(path, Stream.Null, cancellationToken: Token));
		SshSftpException denied = Assert.IsType<SshSftpException>(failed.InnerException);
		Assert.Equal(SshSftpStatusCode.PermissionDenied, denied.Status);
	}

	private async Task<string> ReadAsync(ISshSftpClient sftp, string path)
	{
		using MemoryStream content = new();
		await sftp.DownloadAsync(path, content, cancellationToken: Token);

		return Encoding.UTF8.GetString(content.ToArray());
	}
}
