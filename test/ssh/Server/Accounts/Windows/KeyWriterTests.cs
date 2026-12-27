// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.PublicKeys;
using GoldBull.Ssh.Server.Accounts.Root;
using GoldBull.Ssh.Server.Features;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Tests of the changes of the login keys of a Windows account, made through the public key subsystem.</summary>
/// <remarks>Specification: RFC 4819 sections 4.1 and 4.2; otherwise GoldBull design.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(WindowsTests.PROGRAM_FOLDER)]
public sealed class WindowsKeyWriterTests
{
	// An added key is in a file of the account and the system only, and logs in; a removed one is gone from the text file.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-PKACCOUNTS-018")]
	[SupportedOSPlatform("windows")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns the key it is given.")]
	public async Task KeyWriter_Changes_AreTheAccountsAlone()
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken token = TestContext.Current.CancellationToken;
		using TestAccount account = TestAccount.Create();
		using SshEcdsaPrivateKey added = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		using SshEcdsaPrivateKey written = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		string profile = account.MakeProfile();
		WindowsTests.Authorize(profile, written.PublicKey.Blob.Span);
		string text = Path.Combine(profile, ".ssh", "authorized_keys");
		string library = Path.Combine(profile, ".goldbull-ssh", "authorized_keys.json");
		GiveTo(account, text);
		await using LoginServer server = await StartAsync();
		await using SshPublicKeyClient client = await OpenAsync(server, account);

		await server.ExplainedAsync(async () =>
		{
			await client.AddAsync(new SshAuthorizedKey { Key = added.PublicKey }, cancellationToken: token);
			await client.RemoveAsync(written.PublicKey, cancellationToken: token);

			return true;
		});

		AssertOwnedAlone(library, account.Account.Id);
		AssertOwnedAlone(text, account.Account.Id);
		Assert.Equal("", await File.ReadAllTextAsync(text, token));
		Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(library)!, "*.tmp"));
		_ = await server.ExplainedAsync(() => server.KeyAsync(account.Name, added));
		_ = await Assert.ThrowsAnyAsync<SshException>(() => server.KeyAsync(account.Name, written));
	}

	// A replacement that the system refuses, and one of a file the account does not own, leave the old file and nothing
	// beside it.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-PKACCOUNTS-019")]
	[SupportedOSPlatform("windows")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns the key it is given.")]
	public async Task KeyWriter_FailedWrite_KeepsTheOldFile(bool owned)
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken token = TestContext.Current.CancellationToken;
		using TestAccount account = TestAccount.Create();
		using SshEcdsaPrivateKey written = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		string profile = account.MakeProfile();
		WindowsTests.Authorize(profile, written.PublicKey.Blob.Span);
		string text = Path.Combine(profile, ".ssh", "authorized_keys");
		string before = await File.ReadAllTextAsync(text, token);
		// Made by the test, so the file is the system's until it is given to the account.
		if (owned)
		{
			GiveTo(account, text);
			File.SetAttributes(text, FileAttributes.ReadOnly);
		}

		await using LoginServer server = await StartAsync();
		await using SshPublicKeyClient client = await OpenAsync(server, account);

		try
		{
			_ = await Assert.ThrowsAsync<SshPublicKeySubsystemException>(
				async () => await client.RemoveAsync(written.PublicKey, cancellationToken: token));

			Assert.Equal(before, await File.ReadAllTextAsync(text, token));
			Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(text)!, "*.tmp"));
		}
		finally
		{
			File.SetAttributes(text, FileAttributes.Normal);
		}
	}

	// What the account may not write stays unwritten, and a folder that is a link is refused.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-PKACCOUNTS-020")]
	[SupportedOSPlatform("windows")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns the key it is given.")]
	public async Task KeyWriter_FolderOfOthers_IsNotWritten(bool linked)
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken token = TestContext.Current.CancellationToken;
		using TestAccount account = TestAccount.Create();
		using SshEcdsaPrivateKey added = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		string profile = account.MakeProfile();
		string folder = Path.Combine(profile, ".goldbull-ssh");
		string elsewhere = Path.Combine(profile, "elsewhere-" + Guid.NewGuid().ToString("N"));
		DirectoryInfo target = Directory.CreateDirectory(linked ? elsewhere : folder);

		if (linked)
		{
			WindowsTests.Run("cmd.exe", "/c", "mklink", "/J", folder, elsewhere);
		}
		else
		{
			WindowsTests.Run("icacls.exe", folder, "/inheritance:r", "/grant", "*S-1-5-18:(OI)(CI)F");
		}

		if (!linked)
		{
			WindowsTests.DemandDenied(account, folder, () => File.WriteAllText(Path.Combine(folder, "probe.txt"), "probe"));
		}

		await using LoginServer server = await StartAsync();
		ISshConnection connection = (ISshConnection)await server.PasswordAsync(account.Name, account.Password);
		await using SshPublicKeyClient client = await server.ExplainedAsync(
			async () => await SshPublicKeyClient.OpenAsync(connection, cancellationToken: token));

		Exception? refused = await Record.ExceptionAsync(
			async () => await client.AddAsync(new SshAuthorizedKey { Key = added.PublicKey }, cancellationToken: token));

		if (refused is not SshPublicKeySubsystemException)
		{
			Assert.Fail(
				$"The key was added: {refused?.Message ?? "allowed"}. In the folder: {string.Join(", ", target.GetFileSystemInfos().Select(static one => one.Name))}. "
				+ $"Rights: {WindowsTests.Rights(folder)} Token of a session: {await WindowsTests.TokenAsync(server, connection)}");
		}

		Assert.Empty(target.GetFileSystemInfos());
	}

	private static Task<LoginServer> StartAsync() => LoginServer.StartAsync(
		more: static builder => builder.ConfigureChannels(static channels => channels.AddPublicKeySubsystem("test")),
		childOptions: ["--publickeys"]);

	[SupportedOSPlatform("windows")]
	private static async Task<SshPublicKeyClient> OpenAsync(LoginServer server, TestAccount account)
	{
		ISshConnection connection = (ISshConnection)await server.PasswordAsync(account.Name, account.Password);

		return await server.ExplainedAsync(
			async () => await SshPublicKeyClient.OpenAsync(connection, cancellationToken: TestContext.Current.CancellationToken));
	}

	[SupportedOSPlatform("windows")]
	private static void GiveTo(TestAccount account, string path) =>
		WindowsTests.Run("icacls.exe", path, "/setowner", $"{Environment.MachineName}\\{account.Name}");

	// Owned by the account, with a list of its own that admits the account and the system only.
	[SupportedOSPlatform("windows")]
	private static void AssertOwnedAlone(string path, string account)
	{
		FileSecurity security = new FileInfo(path).GetAccessControl();

		Assert.Equal(account, security.GetOwner(typeof(SecurityIdentifier))!.Value);
		Assert.True(security.AreAccessRulesProtected, $"'{path}' inherits access rules.");
		Assert.All(
			security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>(),
			rule => Assert.Contains(rule.IdentityReference.Value, new[] { account, "S-1-5-18" }));
	}
}
