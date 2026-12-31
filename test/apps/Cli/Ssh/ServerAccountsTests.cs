// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Apps.Cli.Ssh.Doubles;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary><c>serve</c> with operating system accounts: what its file may say and what its rules allow.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServerAccountsTests : IDisposable
{
	private const string RULES = """
		{ "name": "alice", "shell": true }, { "group": "staff", "sftp": true }, { "group": "ops", "exec": true, "forwarding": true }
		""";

	private readonly TestFolder _folder = new();

	public ServerAccountsTests() => TestKeys.Write(_folder["host_key"]);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _folder.Dispose();

	[Theory]
	[InlineData(""" "accounts": "operatingSystem", "users": [ { "name": "a", "noAuthentication": true } ] """, "noAuthentication")]
	[InlineData(""" "accounts": "operatingSystem", "allowPrivilegedShell": true, "users": [] """, "allowPrivilegedShell")]
	[InlineData(""" "accounts": "operatingSystem", "legacyAlgorithms": true, "users": [] """, "legacyAlgorithms")]
	[InlineData(""" "accounts": "operatingSystem", "users": [ { "name": "a", "authorizedKeys": "k" } ] """, "authorizedKeys")]
	[InlineData(""" "accounts": "operatingSystem", "users": [ { "group": "g", "sftpRoot": "." } ] """, "sftpRoot")]
	[InlineData(""" "accounts": "operatingSystem", "users": [ { "name": "a", "group": "g" } ] """, "not both")]
	[InlineData(""" "accounts": "operatingSystem", "users": [ { "shell": true } ] """, "not both")]
	[InlineData(""" "accounts": "operatingSystem", "users": [ { "name": "a" }, { "name": "a" } ] """, "twice")]
	[InlineData(""" "accounts": "ldap", "users": [] """, "operatingSystem")]
	[InlineData(""" "users": [ { "group": "g" } ] """, "accounts")]
	[InlineData(""" "users": [ { "name": "a", "sftp": true } ] """, "accounts")]
	[Trait("Case", "TC-CLI-031")]
	public async Task Accounts_SettingThatDoesNotApply_IsRefusedByName(string settings, string named)
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Skip("Accounts need Linux.");
			return;
		}

		InvalidDataException refused = await Assert.ThrowsAsync<InvalidDataException>(() => LoadAsync(settings));

		Assert.Contains(named, refused.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Accounts_OnWindows_AreRefusedForTheSystem()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Accounts are refused for the system on Windows.");

		InvalidDataException refused = await Assert.ThrowsAsync<InvalidDataException>(
			() => LoadAsync(""" "accounts": "operatingSystem", "users": [ { "name": "a" } ] """));

		Assert.Contains("needs Linux", refused.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("alice", "", true, false, false, false)]
	[InlineData("bob", "staff", false, false, true, false)]
	[InlineData("alice", "staff,ops", true, true, true, true)]
	[InlineData("bob", "ops", false, true, false, true)]
	[InlineData("staff", "alice", false, false, false, false)]
	[Trait("Case", "TC-CLI-032")]
	public async Task Accounts_Rules_AllowByNameAndByGroup(string account, string groups, bool shell, bool exec, bool sftp, bool forwarding)
	{
		ArgumentNullException.ThrowIfNull(groups);

		if (!OperatingSystem.IsLinux())
		{
			Assert.Skip("Accounts need Linux.");
			return;
		}

		ServerConfiguration configuration = await LoadAsync($$""" "accounts": "operatingSystem", "users": [ {{RULES}} ] """);
		ServerAccess access = new(configuration);
		SshAuthenticatedUser user = new()
		{
			UserName = account,
			Methods = ["publickey"],
			Account = new SshAccount
			{
				Name = account,
				Id = "1000",
				HomeDirectory = "/home/" + account,
				Shell = "/bin/sh",
				Groups = [.. groups.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(static name => new SshAccountGroup("100", name))],
			},
		};

		Assert.Equal(shell || exec || sftp || forwarding, await AllowsAsync(access, user, SshAuthorizationKind.Login));
		Assert.Equal(shell, await AllowsAsync(access, user, SshAuthorizationKind.ChannelRequest, request: "shell"));
		Assert.Equal(exec, await AllowsAsync(access, user, SshAuthorizationKind.ChannelRequest, request: "exec"));
		Assert.Equal(sftp, await AllowsAsync(access, user, SshAuthorizationKind.ChannelRequest, request: "subsystem", target: "sftp"));
		Assert.Equal(forwarding, await AllowsAsync(access, user, SshAuthorizationKind.GlobalRequest, request: "tcpip-forward"));
	}

	[Fact]
	[Trait("Case", "TC-CLI-033")]
	public async Task Accounts_ServerWithoutRoot_DoesNotStartAndSaysWhy()
	{
		if (!OperatingSystem.IsLinux() || Environment.IsPrivilegedProcess)
		{
			Assert.Skip("Linux without root only.");
			return;
		}

		await File.WriteAllTextAsync(_folder["server.json"], """{ "port": 0, "accounts": "operatingSystem", "hostKeys": ["host_key"], "users": [] }""", Token);
		Terminal terminal = new();

		int code = await terminal.RunAsync(Token, "serve", "--config", _folder["server.json"]);

		Assert.Equal(2, code);
		Assert.Contains("error:", terminal.Errors, StringComparison.Ordinal);
		Assert.DoesNotContain("listening", terminal.Output, StringComparison.Ordinal);
	}

	private static async Task<bool> AllowsAsync(
		ServerAccess access,
		SshAuthenticatedUser user,
		SshAuthorizationKind kind,
		string? request = null,
		string? target = null) =>
		await access.AuthorizeAsync(
			new SshAuthorizationRequest { User = user, Kind = kind, RequestName = request, Target = target },
			Token) == SshAuthorizationDecision.Allow;

	private async Task<ServerConfiguration> LoadAsync(string settings)
	{
		await File.WriteAllTextAsync(_folder["server.json"], $$"""{ "hostKeys": ["host_key"], {{settings}} }""", Token);

		return await ServerConfiguration.LoadAsync(_folder["server.json"], Token);
	}
}
