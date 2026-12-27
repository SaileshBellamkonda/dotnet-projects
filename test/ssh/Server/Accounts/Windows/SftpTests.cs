// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Server.Accounts.Root;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Policy;
using GoldBull.Ssh.Sftp.Client;
using GoldBull.Ssh.Sftp.FileSystem;
using GoldBull.Ssh.Sftp.Models;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Tests of SFTP of a Windows login: the files are those of its profile folder, reached as the account.</summary>
/// <remarks>Specification: draft-ietf-secsh-filexfer-02 sections 6 and 9; otherwise GoldBull design.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(WindowsTests.PROGRAM_FOLDER)]
public sealed class WindowsSftpTests
{
	// What the client is told "/" is the profile folder, and what it makes there belongs to the account.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-192")]
	[SupportedOSPlatform("windows")]
	public async Task Sftp_ServesTheProfileFolderAsTheAccount()
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken token = TestContext.Current.CancellationToken;
		using TestAccount account = TestAccount.Create();
		string profile = account.MakeProfile();
		await using LoginServer server = await StartAsync();
		await using ISshSftpClient client = await OpenAsync(server, account);

		Assert.Equal("/", await server.ExplainedAsync(async () => await client.GetHomeDirectoryAsync(account.Name, token)));
		await server.ExplainedAsync(async () =>
		{
			await client.CreateDirectoryAsync("made", new SshSftpAttributes(), token);
			await WriteAsync(client, "made/file.txt", "written");

			return true;
		});

		Assert.Equal("written", await File.ReadAllTextAsync(Path.Combine(profile, "made", "file.txt"), token));
		Assert.Equal(account.Account.Id, Owner(new FileInfo(Path.Combine(profile, "made", "file.txt")).GetAccessControl()));
		Assert.Equal(account.Account.Id, Owner(new DirectoryInfo(Path.Combine(profile, "made")).GetAccessControl()));
		Assert.Equal("written", await server.ExplainedAsync(() => ReadAsync(client, "/made/file.txt")));

		// Nothing above the profile folder has a name: a drive is no name of a file.
		await RefusedAsync(server, async () => _ = await client.GetAttributesAsync("..", followFinalLink: true, token));
		await RefusedAsync(server, async () => _ = await client.GetAttributesAsync("/C:/Windows", followFinalLink: true, token));
	}

	// The account may not read a file that only the system may, nor write into a folder that only the system may.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-193")]
	[SupportedOSPlatform("windows")]
	public async Task Sftp_IsRefusedWhatTheAccountMayNot()
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken token = TestContext.Current.CancellationToken;
		using TestAccount account = TestAccount.Create();
		string profile = account.MakeProfile();
		string closed = Path.Combine(profile, "closed.txt");
		string locked = Path.Combine(profile, "locked");
		await File.WriteAllTextAsync(closed, "secret-of-the-system", token);
		WindowsTests.Run("icacls.exe", closed, "/inheritance:r", "/grant", "*S-1-5-18:F");
		_ = Directory.CreateDirectory(locked);
		WindowsTests.Run("icacls.exe", locked, "/inheritance:r", "/grant", "*S-1-5-18:(OI)(CI)F");
		WindowsTests.DemandDenied(account, closed, () => _ = File.ReadAllText(closed));
		WindowsTests.DemandDenied(account, locked, () => File.WriteAllText(Path.Combine(locked, "probe.txt"), "probe"));
		await using LoginServer server = await StartAsync();
		ISshConnection connection = (ISshConnection)await server.PasswordAsync(account.Name, account.Password);
		await using ISshSftpClient client = await OpenAsync(server, connection);

		string Seen() => $"Rights of the file: {WindowsTests.Rights(closed)} Rights of the folder: {WindowsTests.Rights(locked)}";
		string? read = null;
		Exception? reading = await Record.ExceptionAsync(async () => read = await ReadAsync(client, "closed.txt"));

		if (reading is not SshSftpException { Status: SshSftpStatusCode.PermissionDenied })
		{
			Assert.Fail(
				$"SFTP read '{read}' of a file the account may not read: {reading?.Message ?? "allowed"}. {Seen()} "
				+ $"Token of a session: {await WindowsTests.TokenAsync(server, connection)}");
		}

		await RefusedAsync(server, () => WriteAsync(client, "closed.txt", "changed"), Seen);
		await RefusedAsync(server, () => WriteAsync(client, "locked/new.txt", "new"), Seen);

		Assert.Equal("secret-of-the-system", await File.ReadAllTextAsync(closed, token));
		Assert.False(File.Exists(Path.Combine(locked, "new.txt")));

		// The session serves on, so the refusals were of those files alone.
		await server.ExplainedAsync(async () =>
		{
			await WriteAsync(client, "open.txt", "open");

			return true;
		});
		Assert.Equal("open", await File.ReadAllTextAsync(Path.Combine(profile, "open.txt"), token));
	}

	// The rules of the server hold in its process, which the network process has none of.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-194")]
	[SupportedOSPlatform("windows")]
	public async Task Sftp_DeniedPath_IsDeniedByTheServer()
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken token = TestContext.Current.CancellationToken;
		using TestAccount account = TestAccount.Create();
		string profile = account.MakeProfile();
		_ = Directory.CreateDirectory(Path.Combine(profile, "denied"));
		string kept = Path.Combine(profile, "denied", "kept.txt");
		await File.WriteAllTextAsync(kept, "kept", token);
		await using LoginServer server = await StartAsync();
		await using ISshSftpClient client = await OpenAsync(server, account);

		// The second spells the folder as the system would also take it.
		await RefusedAsync(server, async () => _ = await ReadAsync(client, "denied/kept.txt"));
		await RefusedAsync(server, async () => _ = await ReadAsync(client, "DENIED/kept.txt"));
		await RefusedAsync(server, async () => await client.RemoveFileAsync("denied/kept.txt", token));

		Assert.Equal("kept", await File.ReadAllTextAsync(kept, token));
		Assert.Contains(server.Trail(), static one => one.Type == SshAuditEventTypes.POLICY_DECISION && one.Outcome == SshAuditOutcome.Denied);
	}

	private static Task<LoginServer> StartAsync() => LoginServer.StartAsync(
		more: static builder =>
		{
			_ = builder.UseTerminalHandler("test");
			builder.ConfigureChannels(static channels => channels.AddSftpServer("test", static options => options.Enabled = true));
			builder.AddPathPolicy("test", "test", new Rules());
		},
		childOptions: ["--sftp"]);

	[SupportedOSPlatform("windows")]
	private static async Task<ISshSftpClient> OpenAsync(LoginServer server, TestAccount account) =>
		await OpenAsync(server, (ISshConnection)await server.PasswordAsync(account.Name, account.Password));

	private static async Task<ISshSftpClient> OpenAsync(LoginServer server, ISshConnection connection)
	{
		return await server.ExplainedAsync(async () =>
			await new SshSftpClientFactory(new SshSftpClientOptions { Enabled = true }).OpenAsync(connection, TestContext.Current.CancellationToken));
	}

	private static async Task RefusedAsync(LoginServer server, Func<Task> operation, Func<string>? seen = null)
	{
		Exception? refused = await Record.ExceptionAsync(operation);

		Assert.True(
			refused is SshSftpException { Status: SshSftpStatusCode.PermissionDenied },
			$"{refused?.Message ?? "Allowed."} {seen?.Invoke()} Server log: {string.Join(" | ", server.Log)}");
	}

	private static async Task WriteAsync(ISshSftpClient client, string path, string content)
	{
		await using ISshSftpFile file = await client.OpenFileAsync(
			path,
			new SshSftpOpenRequest { Access = SshSftpAccessModes.Write, Disposition = SshSftpOpenDisposition.CreateOrTruncate },
			TestContext.Current.CancellationToken);
		await file.WriteAsync(0, Encoding.UTF8.GetBytes(content), TestContext.Current.CancellationToken);
	}

	private static async Task<string> ReadAsync(ISshSftpClient client, string path)
	{
		await using ISshSftpFile file = await client.OpenFileAsync(
			path,
			new SshSftpOpenRequest { Access = SshSftpAccessModes.Read, Disposition = SshSftpOpenDisposition.OpenExisting },
			TestContext.Current.CancellationToken);
		byte[] buffer = new byte[1024];
		int read = await file.ReadAsync(0, buffer, TestContext.Current.CancellationToken);

		return Encoding.UTF8.GetString(buffer, 0, read);
	}

	[SupportedOSPlatform("windows")]
	private static string Owner(FileSystemSecurity security) => security.GetOwner(typeof(SecurityIdentifier))!.Value;

	// Denies what holds "denied" in a name, written so: what the rules see is the spelling of the disk.
	private sealed class Rules : ISshPathPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(request.Path.Contains("denied", StringComparison.Ordinal)
				? SshAuthorizationDecision.Deny
				: SshAuthorizationDecision.Allow);
	}
}
