// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

using GoldBull.Ssh.Server.Accounts.Root;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;
using GoldBull.Ssh.Server.Terminal;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>What the Windows tests share: who they run as.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class WindowsTests
{
	public static void SkipUnlessWindows() => Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");

	// The CI step for these runs as SYSTEM and fails on a skip.
	public static void SkipUnlessSystem()
	{
		SkipUnlessWindows();

		if (OperatingSystem.IsWindows())
		{
			using WindowsIdentity identity = WindowsIdentity.GetCurrent();
			Assert.SkipUnless(identity.IsSystem, "Runs as SYSTEM.");
		}
	}

	/// <summary>
	/// The tests whose server demands that nobody else may change its files, and those that make such files beside it, are
	/// one collection, so that they do not run at the same time.
	/// </summary>
	public const string PROGRAM_FOLDER = "windows-program-folder";

	/// <summary>Makes the services of a server whose child processes run the separation host.</summary>
	public static ServiceProvider Services()
	{
		ServiceCollection services = new();
		_ = services.AddSshServer().UseOperatingSystemAccounts("test");
		_ = services.Configure<SshServerSeparationOptions>(options => options.Command =
			new SshNetworkCommand(Path.Combine(AppContext.BaseDirectory, "GoldBull.Ssh.SeparationHost.exe"), [])
			{
				Suffix = ["--accounts"],
			});

		return services.BuildServiceProvider();
	}

	/// <summary>Starts a server as a program registers it: with a terminal handler, which its processes have too.</summary>
	public static Task<LoginServer> StartServerAsync(Action<SshOperatingSystemAccountOptions>? configure = null) =>
		LoginServer.StartAsync(configure, more: static builder => builder.UseTerminalHandler("test"));

	/// <summary>Runs a command and gives its output; a refusal says what the server logged.</summary>
	public static Task<string> OutputAsync(LoginServer server, ISshConnection connection, string command) =>
		server.ExplainedAsync(() => UserSessions.OutputAsync(connection, command));

	/// <summary>Says whether the registry hive of an account is loaded, which its profile brings.</summary>
	public static bool ProfileLoaded(string sid)
	{
		using RegistryKey? hive = OperatingSystem.IsWindows() ? Microsoft.Win32.Registry.Users.OpenSubKey(sid) : null;

		return hive is not null;
	}

	/// <summary>Waits, at most half a minute, until a condition holds.</summary>
	public static async Task UntilAsync(Func<bool> holds, string what)
	{
		for (int i = 0; i < 600 && !holds(); i++)
		{
			await Task.Delay(50, TestContext.Current.CancellationToken);
		}

		Assert.True(holds(), what);
	}

	/// <summary>Writes a key as an entry of the authorized_keys file of a profile folder.</summary>
	public static void Authorize(string profile, ReadOnlySpan<byte> blob)
	{
		_ = Directory.CreateDirectory(Path.Combine(profile, ".ssh"));
		File.WriteAllText(
			Path.Combine(profile, ".ssh", "authorized_keys"),
			$"ecdsa-sha2-nistp256 {Convert.ToBase64String(blob)}\n");
	}

	// The process ids of the program of the name that run as the account, asked of the system.
	public static int[] ProcessesOf(string account, string image)
	{
		ProcessStartInfo start = new(
			Path.Combine(Environment.SystemDirectory, "tasklist.exe"),
			["/fo", "csv", "/nh", "/fi", $"USERNAME eq {Environment.MachineName}\\{account}", "/fi", $"IMAGENAME eq {image}"])
		{
			RedirectStandardOutput = true,
		};
		using Process process = Process.Start(start)!;
		string listed = process.StandardOutput.ReadToEnd();
		process.WaitForExit();
		Assert.True(process.ExitCode == 0, $"tasklist.exe failed with exit code {process.ExitCode}.");

		// "image","process id",...; a line that says nothing matched has no quote.
		return [.. listed.Split('\n', StringSplitOptions.RemoveEmptyEntries)
			.Where(static line => line.StartsWith('"'))
			.Select(static line => int.Parse(line.Split("\",\"")[1], CultureInfo.InvariantCulture))];
	}

	/// <summary>
	/// Requires that the system itself refuses the account an access, tried outside the server with a logon of its own, so
	/// that what a test expects the server to refuse is refused by the rights and not by chance.
	/// </summary>
	[SupportedOSPlatform("windows")]
	public static void DemandDenied(TestAccount account, string path, Action access)
	{
		using SshWindowsLogon logon = SshWindowsTokens.LogOnWithPassword(account.Account, account.Password);
		Exception? refused = Record.Exception(() => WindowsIdentity.RunImpersonated(logon.Token, access));

		Assert.True(
			refused is UnauthorizedAccessException,
			$"Outside the server, {account.Name} was not refused '{path}': {refused?.ToString() ?? "allowed"}. Rights: {Rights(path)}");
	}

	/// <summary>Leaves a file or folder to the system alone: owned by it, with a list that holds nothing else.</summary>
	/// <remarks>
	/// The whole list is written. What a profile folder passes on is not marked as inherited, so removing inheritance
	/// leaves the entry of the account. The system owns it, since an owner may change the list.
	/// </remarks>
	[SupportedOSPlatform("windows")]
	public static void LeaveToTheSystem(string path)
	{
		SecurityIdentifier system = new(WellKnownSidType.LocalSystemSid, domainSid: null);
		bool folder = Directory.Exists(path);
		FileSystemSecurity security = folder ? new DirectorySecurity() : new FileSecurity();
		security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		security.SetOwner(system);
		security.AddAccessRule(new FileSystemAccessRule(
			system,
			FileSystemRights.FullControl,
			folder ? InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit : InheritanceFlags.None,
			PropagationFlags.None,
			AccessControlType.Allow));

		if (security is DirectorySecurity list)
		{
			new DirectoryInfo(path).SetAccessControl(list);
		}
		else
		{
			new FileInfo(path).SetAccessControl((FileSecurity)security);
		}

		// Read back, so that a setup that did not take fails here and says what is there.
		FileSystemSecurity set = folder ? new DirectoryInfo(path).GetAccessControl() : new FileInfo(path).GetAccessControl();
		FileSystemAccessRule[] rules =
			[.. set.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()];

		Assert.True(
			system.Equals(set.GetOwner(typeof(SecurityIdentifier))) && rules.Length > 0 && rules.All(rule => system.Equals(rule.IdentityReference)),
			$"'{path}' is not the system's alone: {Rights(path)}");
	}

	/// <summary>Gets the owner and the access list of a file or folder, as icacls says them.</summary>
	public static string Rights(string path) => Run("icacls.exe", path);

	/// <summary>Gets what a session of the account says of its own token.</summary>
	public static Task<string> TokenAsync(LoginServer server, ISshConnection connection) =>
		OutputAsync(server, connection, "whoami /all /fo list");

	/// <summary>Runs a program of the system and requires it to succeed. Its arguments are never printed.</summary>
	public static string Run(string program, params string[] arguments)
	{
		ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, program), arguments)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		using Process process = Process.Start(start)!;
		string output = process.StandardOutput.ReadToEnd();
		output += process.StandardError.ReadToEnd();
		process.WaitForExit();
		Assert.True(process.ExitCode == 0, $"{program} failed with exit code {process.ExitCode}: {output}");

		return output;
	}
}

/// <summary>A local account that exists for one test, on a machine that is thrown away afterwards.</summary>
/// <remarks>
/// <para>
/// Accounts are made only when <c>GOLDBULL_SSH_DISPOSABLE_MACHINE</c> is <c>1</c>, which the script of the SYSTEM tests
/// sets in CI only. The password is made when the test runs and is never written anywhere.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed partial class TestAccount : IDisposable
{
	private const string ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
	private const uint NORMAL_SCRIPT = 0x0201;
	private const uint DISABLED = 0x0002;

	private TestAccount(string name, string password)
	{
		Name = name;
		Password = password;
	}

	public string Name { get; }

	public string Password { get; }

	/// <summary>Gets the account as the provider of the library finds it.</summary>
	public SshAccount Account =>
		SshWindowsAccountProvider.Find(SshWindowsAccountName.Parse(Name)!) ?? throw new InvalidOperationException($"{Name} is not found.");

	public static TestAccount Create(bool administrator = false)
	{
		Assert.True(
			Environment.GetEnvironmentVariable("GOLDBULL_SSH_DISPOSABLE_MACHINE") == "1",
			"This test creates a local account and runs only on a disposable CI machine: GOLDBULL_SSH_DISPOSABLE_MACHINE is not 1.");
		string name = "gbssh" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
		string password = RandomNumberGenerator.GetString(ALPHABET, 24) + "aZ9!";
		nint namePointer = Marshal.StringToHGlobalUni(name);
		nint passwordPointer = Marshal.StringToHGlobalUni(password);

		try
		{
			UserInformation1 information = new()
			{
				Name = namePointer,
				Password = passwordPointer,
				Privilege = 1,
				Flags = NORMAL_SCRIPT,
			};
			int error = AddUser(null, 1, in information, out _);
			Assert.True(error == 0, $"NetUserAdd failed with error {error}.");
		}
		finally
		{
			Marshal.ZeroFreeGlobalAllocUnicode(passwordPointer);
			Marshal.FreeHGlobal(namePointer);
		}

		TestAccount account = new(name, password);

		try
		{
			account.Join(WellKnownSidType.BuiltinUsersSid);

			if (administrator)
			{
				account.Join(WellKnownSidType.BuiltinAdministratorsSid);
			}

			return account;
		}
		catch
		{
			account.Dispose();

			throw;
		}
	}

	public void Disable() => Set(1008, NORMAL_SCRIPT | DISABLED);

	public void ExpireYesterday() => Set(1017, (uint)DateTimeOffset.UtcNow.AddDays(-2).ToUnixTimeSeconds());

	public void ExpirePassword() => WindowsTests.Run("net.exe", "user", Name, "/logonpasswordchg:yes");

	/// <summary>Logs on once with the profile loaded, which makes the profile folder.</summary>
	/// <returns>The folder.</returns>
	public string MakeProfile()
	{
		using SshWindowsLogon logon = SshWindowsTokens.LogOnWithPassword(Account, Password);
		nint name = Marshal.StringToHGlobalUni(Name);

		try
		{
			ProfileInformation profile = new() { Size = (uint)Marshal.SizeOf<ProfileInformation>(), Flags = 1, UserName = name };
			Assert.True(LoadUserProfile(logon.Token.DangerousGetHandle(), ref profile), $"LoadUserProfile failed with error {Marshal.GetLastPInvokeError()}.");

			try
			{
				return SshWindowsKeyReader.ProfileFolder(logon.Token) ?? throw new InvalidOperationException("No profile folder.");
			}
			finally
			{
				_ = UnloadUserProfile(logon.Token.DangerousGetHandle(), profile.Profile);
			}
		}
		finally
		{
			Marshal.FreeHGlobal(name);
		}
	}

	public void Dispose()
	{
		try
		{
			if (SshWindowsAccountProvider.Find(SshWindowsAccountName.Parse(Name)!) is { } account)
			{
				// Fails when no profile was made.
				_ = DeleteProfile(account.Id, null, null);
			}
		}
		finally
		{
			int error = DeleteUser(null, Name);
			Assert.True(error == 0, string.Create(CultureInfo.InvariantCulture, $"NetUserDel failed with error {error}."));
		}
	}

	private void Set(int level, uint value)
	{
		int error = SetUser(null, Name, level, in value, out _);
		Assert.True(error == 0, $"NetUserSetInfo({level}) failed with error {error}.");
	}

	private void Join(WellKnownSidType type)
	{
		// The name of the group depends on the language of the system.
		string group = new SecurityIdentifier(type, null).Translate(typeof(NTAccount)).Value;
		group = group[(group.IndexOf('\\', StringComparison.Ordinal) + 1)..];
		nint member = Marshal.StringToHGlobalUni($"{Environment.MachineName}\\{Name}");

		try
		{
			// LOCALGROUP_MEMBERS_INFO_3 is one string.
			int error = AddMembers(null, group, 3, in member, 1);
			Assert.True(error == 0, $"NetLocalGroupAddMembers({group}) failed with error {error}.");
		}
		finally
		{
			Marshal.FreeHGlobal(member);
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct UserInformation1
	{
		public nint Name;
		public nint Password;
		public uint PasswordAge;
		public uint Privilege;
		public nint HomeDirectory;
		public nint Comment;
		public uint Flags;
		public nint ScriptPath;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct ProfileInformation
	{
		public uint Size;
		public uint Flags;
		public nint UserName;
		public nint ProfilePath;
		public nint DefaultPath;
		public nint ServerName;
		public nint PolicyPath;
		public nint Profile;
	}

	[LibraryImport("netapi32.dll", EntryPoint = "NetUserAdd", StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static partial int AddUser(string? server, int level, in UserInformation1 information, out uint parameter);

	[LibraryImport("netapi32.dll", EntryPoint = "NetUserSetInfo", StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static partial int SetUser(string? server, string user, int level, in uint value, out uint parameter);

	[LibraryImport("netapi32.dll", EntryPoint = "NetUserDel", StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static partial int DeleteUser(string? server, string user);

	[LibraryImport("netapi32.dll", EntryPoint = "NetLocalGroupAddMembers", StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static partial int AddMembers(string? server, string group, int level, in nint members, int count);

	[LibraryImport("userenv.dll", EntryPoint = "LoadUserProfileW", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool LoadUserProfile(nint token, ref ProfileInformation profile);

	[LibraryImport("userenv.dll", EntryPoint = "UnloadUserProfile", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool UnloadUserProfile(nint token, nint profile);

	[LibraryImport("userenv.dll", EntryPoint = "DeleteProfileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool DeleteProfile(string sid, string? path, string? computer);
}
