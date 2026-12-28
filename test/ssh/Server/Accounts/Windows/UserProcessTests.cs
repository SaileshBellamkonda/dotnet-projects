// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Accounts.Root;
using GoldBull.Ssh.Server.Separation.UserProcess;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Tests of the process a Windows login starts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(WindowsTests.PROGRAM_FOLDER)]
public sealed class WindowsUserProcessTests
{
	// The process of a login by password, and of one by a key that the key process read, is of the account and has its
	// profile loaded.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-182")]
	[SupportedOSPlatform("windows")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns the key it is given.")]
	public async Task Command_OfALogin_RunsAsTheAccountWithItsProfile(bool byKey)
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		string sid = account.Account.Id;
		string profile = account.MakeProfile();
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		WindowsTests.Authorize(profile, key.PublicKey.Blob.Span);
		await using LoginServer server = await WindowsTests.StartServerAsync();
		ISshConnection connection = (ISshConnection)await (byKey
			? server.KeyAsync(account.Name, key)
			: server.PasswordAsync(account.Name, account.Password));

		string said = await WindowsTests.OutputAsync(server, connection, "whoami & echo %USERNAME% & echo %USERPROFILE%");

		string[] lines = said.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		Assert.Equal(3, lines.Length);
		Assert.EndsWith("\\" + account.Name, lines[0], StringComparison.OrdinalIgnoreCase);
		Assert.Equal(account.Name, lines[1], ignoreCase: true);
		Assert.Equal(profile, lines[2], ignoreCase: true);
		Assert.True(WindowsTests.ProfileLoaded(sid), "The profile is not loaded while the login holds it.");

		await connection.DisposeAsync();

		await WindowsTests.UntilAsync(() => !WindowsTests.ProfileLoaded(sid), "The profile stayed loaded after the login.");
	}

	// A profile that cannot be loaded refuses the session, whether the system fails or gives a temporary one instead.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-191")]
	[SupportedOSPlatform("windows")]
	public async Task Command_OfAnAccountWhoseProfileCannotBeLoaded_IsRefused()
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		string profile = account.MakeProfile();

		foreach (string log in Directory.GetFiles(profile, "ntuser.dat.LOG*", new EnumerationOptions { AttributesToSkip = 0 }))
		{
			File.Delete(log);
		}

		string hive = Path.Combine(profile, "NTUSER.DAT");
		FileAttributes attributes = File.GetAttributes(hive);
		File.SetAttributes(hive, FileAttributes.Normal);
		await File.WriteAllTextAsync(hive, "not a registry hive", TestContext.Current.CancellationToken);
		File.SetAttributes(hive, attributes);
		await using LoginServer server = await WindowsTests.StartServerAsync();
		ISshConnection connection = (ISshConnection)await server.PasswordAsync(account.Name, account.Password);

		_ = await Assert.ThrowsAnyAsync<SshException>(() => UserSessions.OutputAsync(connection, "whoami"));

		await WindowsTests.UntilAsync(
			() => server.Log.Any(static line => line.Contains("profile", StringComparison.OrdinalIgnoreCase)),
			"The server did not say that the profile is why: " + string.Join(" | ", server.Log));
	}

	// The variables of a session add to those of the account and replace none that names the user or where programs are.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-183")]
	public void Variables_OfASession_ReplaceNoneThatNameTheUserOrThePrograms()
	{
		Dictionary<string, string> login = new(StringComparer.OrdinalIgnoreCase)
		{
			["Path"] = "C:\\Windows",
			["USERNAME"] = "alice",
			["USERPROFILE"] = "C:\\Users\\alice",
		};
		Dictionary<string, string> session = new(StringComparer.Ordinal)
		{
			["PATH"] = "C:\\evil",
			["username"] = "bob",
			["UserProfile"] = "C:\\evil",
			["COMSPEC"] = "C:\\evil\\cmd.exe",
			["DOTNET_STARTUP_HOOKS"] = "C:\\evil.dll",
			["COR_ENABLE_PROFILING"] = "1",
			["PSModulePath"] = "C:\\evil",
			["LANG"] = "de",
		};

		Dictionary<string, string> variables = SshUserEnvironment.ComposeForWindows(login, session);

		Assert.Equal(["LANG", "Path", "USERNAME", "USERPROFILE"], variables.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("C:\\Windows", variables["PATH"]);
		Assert.Equal("alice", variables["USERNAME"]);
		Assert.Equal("de", variables["LANG"]);
	}
}
