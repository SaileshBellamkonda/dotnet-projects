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

	/// <summary>TC-ACCOUNTS-056: disposing of a login returns when the session is closed, however slow its modules are.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-056")]
	public async Task PamHelper_SlowClose_IsWaitedFor()
	{
		KeyHomes.SkipUnlessContainer();
		PamSessions.Clear();
		await using Services services = new();
		ISshAccountLogin login = services.BeginLogin();
		Assert.Null(await login.FindRefusalAsync(await services.UserAsync(PamSessions.USER), TestContext.Current.CancellationToken));
		// Longer than a helper without a session is given to end.
		using IDisposable slow = PamSessions.Slow(PamSessions.SLOW_CLOSE);

		await login.DisposeAsync();

		Assert.Contains("close_session " + PamSessions.USER, PamSessions.Lines());
	}

	/// <summary>TC-ACCOUNTS-109: a login counts against the limit of its account until its session is closed.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-109")]
	public async Task PamHelper_LoginStillEnding_Counts()
	{
		KeyHomes.SkipUnlessContainer();
		PamSessions.Clear();
		await using Services services = new(static options => options.MaximumConnectionsPerAccount = 1);
		SshAuthenticatedUser user = await services.UserAsync(PamSessions.USER);
		ISshAccountLogin first = services.BeginLogin();
		Assert.Null(await first.FindRefusalAsync(user, TestContext.Current.CancellationToken));
		using IDisposable slow = PamSessions.Slow(PamSessions.SLOW_CLOSE);

		Task ending = first.DisposeAsync().AsTask();
		await using ISshAccountLogin second = services.BeginLogin();
		Assert.Equal(
			"The account is logged in as often as it may be.",
			await second.FindRefusalAsync(user, TestContext.Current.CancellationToken));

		await ending;
		await using ISshAccountLogin third = services.BeginLogin();
		Assert.Null(await third.FindRefusalAsync(user, TestContext.Current.CancellationToken));
	}

	/// <summary>TC-ACCOUNTS-057: a login that is given up while the session opens still closes it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-057")]
	public async Task PamHelper_GivenUpWhileOpening_ClosesTheSession()
	{
		KeyHomes.SkipUnlessContainer();
		PamSessions.Clear();
		await using Services services = new();
		await using ISshAccountLogin login = services.BeginLogin();
		SshAuthenticatedUser user = await services.UserAsync(PamSessions.GIVEN_UP);
		using IDisposable slow = PamSessions.Slow(PamSessions.SLOW_OPEN);
		using CancellationTokenSource givenUp = new(TimeSpan.FromSeconds(2));

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await login.FindRefusalAsync(user, givenUp.Token));

		// As a server that stops does: it returns when the helper that was left is gone.
		await login.DisposeAsync();

		Assert.Contains("close_session " + PamSessions.GIVEN_UP, PamSessions.Lines());
	}

	/// <summary>TC-ACCOUNTS-058: the session is closed when the server is killed.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-058")]
	public async Task PamHelper_ServerKilled_ClosesTheSession()
	{
		KeyHomes.SkipUnlessContainer();
		PamSessions.Clear();
		string host = Path.Combine(AppContext.BaseDirectory, "GoldBull.Ssh.SeparationHost");
		using Process server = Process.Start(new ProcessStartInfo(host, ["session", PamSessions.KILLED]) { RedirectStandardOutput = true })!;
		Assert.Equal("open", await server.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken));

		server.Kill();

		await PamSessions.WaitForAsync("close_session " + PamSessions.KILLED);
		await WaitForNoHelperAsync();
	}

	/// <summary>TC-ACCOUNTS-059: a helper that a password did not get through with is ended.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-059")]
	public async Task PamHelper_WrongPassword_LeavesNoProcess()
	{
		KeyHomes.SkipUnlessContainer();
		await using Services services = new();
		await using ISshAccountLogin login = services.BeginLogin();

		Assert.Equal(SshPasswordStatus.Rejected, await VerifyAsync(login, PamSessions.USER, "wrong-password"));

		await WaitForNoHelperAsync();
	}

	/// <summary>TC-ACCOUNTS-072: a place is held while a password is checked and no longer.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-072")]
	public async Task PamHelper_PasswordChecks_AreBounded()
	{
		KeyHomes.SkipUnlessContainer();
		await using Services services = new(options => options.MaximumPamHelpers = 1);
		await using ISshAccountLogin first = services.BeginLogin();
		await using ISshAccountLogin second = services.BeginLogin();
		await first.PrepareAsync(client: null, TestContext.Current.CancellationToken);

		using (CancellationTokenSource waiting = new(TimeSpan.FromSeconds(1)))
		{
			_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await second.PrepareAsync(client: null, waiting.Token));
		}

		// A login that needs no password takes no place.
		await using ISshAccountLogin byKey = services.BeginLogin();
		Assert.Null(await byKey.FindRefusalAsync(await services.UserAsync(KeyHomes.BOB), TestContext.Current.CancellationToken));

		// Neither a password that passed nor one that did not holds the place afterwards.
		Assert.Equal(SshPasswordStatus.Accepted, await VerifyAsync(first, PamSessions.USER, PamSessions.PASSWORD));
		Assert.Equal(SshPasswordStatus.Rejected, await VerifyAsync(second, PamSessions.USER, "wrong-password"));
		Assert.Equal(SshPasswordStatus.Accepted, await VerifyAsync(second, PamSessions.USER, PamSessions.PASSWORD));
	}

	private static async Task WaitForNoHelperAsync()
	{
		Stopwatch waited = Stopwatch.StartNew();

		while (Helpers("helper:" + SshLinuxPamHelper.ROLE).Any() && waited.Elapsed < TimeSpan.FromSeconds(20))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
		}

		Assert.Empty(Helpers("helper:" + SshLinuxPamHelper.ROLE));
	}

	// The processes of the role, whoever started them, by their command line (proc(5)).
	private static IEnumerable<string> Helpers(string mode)
	{
		foreach (string folder in Directory.GetDirectories("/proc").Where(static one => int.TryParse(Path.GetFileName(one), out _)))
		{
			bool found = false;

			try
			{
				found = File.ReadAllText(Path.Combine(folder, "cmdline")).Split('\0').Contains(mode, StringComparer.Ordinal);
			}
			catch (IOException)
			{
				// It ended meanwhile.
			}

			if (found)
			{
				yield return folder;
			}
		}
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
