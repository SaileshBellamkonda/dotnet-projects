// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Accounts.Linux;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>The PAM helper of a connection checks passwords and accounts and holds the session, with the service of the server.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
[Collection(nameof(KeyHomes))]
public sealed class PamHelperTests
{
	/// <summary>TC-ACCOUNTS-050: the right password is taken and a wrong one is not.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-050")]
	public async Task PamHelper_Password_IsChecked()
	{
		KeyHomes.SkipUnlessContainer();
		await using Services services = new();
		await using ISshAccountLogin login = services.BeginLogin();

		// A failure first, as a client that types wrong: the same connection goes on.
		Assert.Equal(SshPasswordStatus.Rejected, await VerifyAsync(login, PamSessions.USER, "wrong-password"));
		Assert.Equal(SshPasswordStatus.Accepted, await VerifyAsync(login, PamSessions.USER, PamSessions.PASSWORD));
	}

	/// <summary>TC-ACCOUNTS-051: a name without an account and a locked or empty password are not taken.</summary>
	/// <param name="user">The user.</param>
	/// <param name="password">The password offered.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData("goldbull-nobody-here", PamSessions.PASSWORD)]
	[InlineData(PamSessions.LOCKED, PamSessions.PASSWORD)]
	[InlineData(PamSessions.EMPTY, "")]
	[InlineData(KeyHomes.TOOR, PamSessions.PASSWORD)]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-051")]
	public async Task PamHelper_PasswordThatCannotLogIn_IsRejected(string user, string password)
	{
		ArgumentNullException.ThrowIfNull(password);
		KeyHomes.SkipUnlessContainer();
		// The account with user id 0 is named: its password does not log it in even then.
		await using Services services = new(options => options.PrivilegedAccounts.Add(KeyHomes.TOOR));
		await using ISshAccountLogin login = services.BeginLogin();

		Assert.Equal(SshPasswordStatus.Rejected, await VerifyAsync(login, user, password));
	}

	/// <summary>TC-ACCOUNTS-052: the session of an admitted account is open until the login is disposed of.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-052")]
	public async Task PamHelper_Admitted_HoldsTheSessionUntilDisposed()
	{
		KeyHomes.SkipUnlessContainer();
		PamSessions.Clear();
		await using Services services = new();
		ISshAccountLogin login = services.BeginLogin();

		Assert.Null(await login.FindRefusalAsync(await services.UserAsync(PamSessions.USER), TestContext.Current.CancellationToken));
		Assert.Equal(["open_session " + PamSessions.USER], PamSessions.Lines());

		await login.DisposeAsync();
		await PamSessions.WaitForAsync("close_session " + PamSessions.USER);
	}

	/// <summary>TC-ACCOUNTS-053: PAM ending with another user id than the account refuses.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-053")]
	public async Task PamHelper_OtherUserId_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		PamSessions.Clear();
		await using Services services = new();
		await using ISshAccountLogin login = services.BeginLogin();
		SshAuthenticatedUser user = await services.UserAsync(PamSessions.USER);
		SshAccount bob = (await services.UserAsync(KeyHomes.BOB)).Account!;

		// The name of one account with the id of another, as a module that changes PAM_USER would leave it.
		string? refusal = await login.FindRefusalAsync(
			new SshAuthenticatedUser
			{
				UserName = user.UserName,
				Account = new SshAccount
				{
					Name = PamSessions.USER,
					Id = bob.Id,
					HomeDirectory = user.Account!.HomeDirectory,
					Shell = user.Account.Shell,
					Groups = user.Account.Groups,
				},
				Methods = ["publickey"],
			},
			TestContext.Current.CancellationToken);

		Assert.Equal("PAM ended with another user than the account.", refusal);
		Assert.Empty(PamSessions.Lines());
	}

	/// <summary>TC-ACCOUNTS-054: without the service file nothing passes, since the library would take another service.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-054")]
	public async Task PamHelper_NoServiceFile_RefusesEverything()
	{
		KeyHomes.SkipUnlessContainer();
		await using Services services = new(pamService: "goldbull-none");
		await using ISshAccountLogin login = services.BeginLogin();

		Assert.Equal(SshPasswordStatus.Rejected, await VerifyAsync(login, PamSessions.USER, PamSessions.PASSWORD));
		Assert.Equal(
			"The PAM service file of the server is missing.",
			await login.FindRefusalAsync(await services.UserAsync(PamSessions.USER), TestContext.Current.CancellationToken));
	}

	/// <summary>TC-ACCOUNTS-055: the helper may gain privileges, which what it starts for a user has to be able to.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-055")]
	public async Task PamHelper_Process_KeepsTheRightToGainPrivileges()
	{
		KeyHomes.SkipUnlessContainer();
		await using Services services = new();

		// A key reader first, so that the thread that gives privileges up has done so.
		await using ISshHelperProcess reader = await services.Launcher.StartAsync(
			SshLinuxKeyReader.ROLE, identity: null, serverName: null, TestContext.Current.CancellationToken);
		await using ISshHelperProcess helper = await services.Launcher.StartAsync(
			SshLinuxPamHelper.ROLE, identity: null, serverName: null, TestContext.Current.CancellationToken);

		Assert.Equal("1", NoNewPrivileges(SshLinuxKeyReader.ROLE));
		Assert.Equal("0", NoNewPrivileges(SshLinuxPamHelper.ROLE));
	}

	private static async Task<SshPasswordStatus> VerifyAsync(ISshAccountLogin login, string user, string password) =>
		(await login.VerifyAsync(
			new SshPasswordAttempt { UserName = user, Password = password.ToCharArray() },
			TestContext.Current.CancellationToken)).Status;

	// NoNewPrivs of proc(5), of the process of this one that runs the role.
	private static string NoNewPrivileges(string role)
	{
		string parent = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);

		foreach (string folder in Directory.GetDirectories("/proc").Where(static one => int.TryParse(Path.GetFileName(one), out _)))
		{
			try
			{
				if (!File.ReadAllText(Path.Combine(folder, "cmdline")).Split('\0').Contains("helper:" + role, StringComparer.Ordinal))
				{
					continue;
				}

				string[] status = File.ReadAllLines(Path.Combine(folder, "status"));

				if (Value(status, "PPid") == parent)
				{
					return Value(status, "NoNewPrivs");
				}
			}
			catch (IOException)
			{
				// It ended meanwhile.
			}
		}

		throw new UnreachableException("No process of the role.");

		static string Value(string[] status, string name) =>
			status.Single(line => line.StartsWith(name + ":", StringComparison.Ordinal))[(name.Length + 1)..].Trim();
	}

	/// <summary>The services of a server with accounts, whose helpers are processes of the separation host.</summary>
	private sealed class Services : IAsyncDisposable
	{
		private readonly ServiceProvider _provider;

		public Services(Action<SshOperatingSystemAccountOptions>? configure = null, string? pamService = null)
		{
			ServiceCollection services = new();
			_ = services.AddSshServer().UseOperatingSystemAccounts("test", configure);
			string host = Path.Combine(AppContext.BaseDirectory, "GoldBull.Ssh.SeparationHost");
			_ = services.Configure<SshServerSeparationOptions>(options =>
			{
				options.Command = new SshNetworkCommand(host, []) { Suffix = ["--accounts"] };
				options.PamService = pamService ?? options.PamService;
			});
			_provider = services.BuildServiceProvider();
		}

		public ISshHelperProcessLauncher Launcher => _provider.GetRequiredService<ISshHelperProcessLauncher>();

		public ISshAccountLogin BeginLogin() => _provider.GetRequiredService<ISshAccountPolicy>().BeginLogin();

		// A user as the server makes one for a login by a key.
		public async Task<SshAuthenticatedUser> UserAsync(string name)
		{
			SshAccount account = (await _provider.GetRequiredService<ISshAccountProvider>().FindAsync(name, TestContext.Current.CancellationToken))!;

			return new SshAuthenticatedUser { UserName = account.Name, Account = account, Methods = ["publickey"] };
		}

		public ValueTask DisposeAsync() => _provider.DisposeAsync();
	}
}
