// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

namespace GoldBull.Ssh.Server.Windows;

/// <summary>What has to hold before a separated server starts on Windows.</summary>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("windows")]
public sealed class StartupTests
{
	/// <summary>TC-WINDOWS-017: a server that does not run as SYSTEM does not start.</summary>
	[Fact]
	[Trait("Case", "TC-WINDOWS-017")]
	public void Startup_NotSystem_Fails()
	{
		WindowsSupport.SkipUnlessWindows();

		SecurityIdentifier service = new(WellKnownSidType.LocalServiceSid, domainSid: null);
		SshServerSeparationOptions separation = new() { Command = new SshNetworkCommand(WindowsSupport.Host, []) };

		IReadOnlyList<string> failures = SshWindowsPreconditions.Check(separation, service, runtimeRoot: null);

		Assert.Contains(failures, static failure => failure.Contains("SYSTEM", StringComparison.Ordinal));
	}

	/// <summary>TC-WINDOWS-018: a host key file that others can read is refused, one of SYSTEM and the administrators is taken.</summary>
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-WINDOWS-018")]
	public void Startup_HostKeyFile_ReadableByUsersIsRefused()
	{
		WindowsSupport.SkipUnlessSystem();

		using Folder folder = new();
		string key = folder.File("key");
		List<string> failures = [];

		SshWindowsPreconditions.CheckKeyFile(key, failures);
		Assert.Empty(failures);

		Grant(key, WellKnownSidType.BuiltinUsersSid, FileSystemRights.Read);
		SshWindowsPreconditions.CheckKeyFile(key, failures);
		Assert.Single(failures);
	}

	/// <summary>TC-WINDOWS-019: a program folder with a file that others can change is refused, as is a missing file.</summary>
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-WINDOWS-019")]
	public void Startup_WritableFileInTheTree_IsRefused()
	{
		WindowsSupport.SkipUnlessSystem();

		using Folder folder = new();
		string file = folder.File("library.dll");
		List<string> failures = [];

		SshWindowsPreconditions.CheckTree("file of the application", folder.Path, SshWindowsPreconditions.MOST_FILES, failures);
		Assert.Empty(failures);

		Grant(file, WellKnownSidType.BuiltinUsersSid, FileSystemRights.Write);
		SshWindowsPreconditions.CheckTree("file of the application", folder.Path, SshWindowsPreconditions.MOST_FILES, failures);
		Assert.Single(failures);

		SshWindowsPreconditions.CheckFile("program of the server", System.IO.Path.Combine(folder.Path, "none"), 0, failures);
		Assert.Equal(2, failures.Count);
	}

	private static void Grant(string file, WellKnownSidType account, FileSystemRights rights)
	{
		FileInfo info = new(file);
		FileSecurity security = info.GetAccessControl();
		security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(account, domainSid: null), rights, AccessControlType.Allow));
		info.SetAccessControl(security);
	}

	// A folder that only SYSTEM and the administrators have anything in, under the temporary folder of SYSTEM.
	private sealed class Folder : IDisposable
	{
		public Folder()
		{
			Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "goldbull-ssh-" + Guid.NewGuid().ToString("N"));
			DirectoryInfo directory = Directory.CreateDirectory(Path);
			DirectorySecurity security = new();
			security.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, domainSid: null));
			security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

			foreach (WellKnownSidType trusted in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
			{
				security.AddAccessRule(new FileSystemAccessRule(
					new SecurityIdentifier(trusted, domainSid: null),
					FileSystemRights.FullControl,
					InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
					PropagationFlags.None,
					AccessControlType.Allow));
			}

			directory.SetAccessControl(security);
		}

		public string Path { get; }

		public string File(string name)
		{
			string file = System.IO.Path.Combine(Path, name);
			System.IO.File.WriteAllText(file, name);

			return file;
		}

		public void Dispose() => Directory.Delete(Path, recursive: true);
	}
}
