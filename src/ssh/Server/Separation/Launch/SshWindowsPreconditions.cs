// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>What has to hold on a Windows system before a separated server starts on it.</summary>
/// <remarks>
/// <para>
/// The server runs as SYSTEM, and what a network process is made of can be changed by nobody but SYSTEM, the
/// administrators and TrustedInstaller: the program, every file of the application folder and of the folders of the .NET
/// runtime, and the named host key files, which nobody else may read either. On the folders above them only the rights to
/// replace or remove what is in them count, because the root of a drive lets every user make folders. Junctions and
/// symbolic links are followed and both sides looked at. The owners and lists are those of
/// <see href="https://learn.microsoft.com/en-us/windows/win32/secauthz/access-control-lists">access control lists</see>.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class SshWindowsPreconditions
{
	/// <summary>More than the files of an application and of its runtime.</summary>
	public const int MOST_FILES = 50_000;

	private const string TRUSTED_INSTALLER = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
	private const string OWNER_RIGHTS = "S-1-3-4";

	// The generic rights of an access mask, which a list may still hold.
	private const int GENERIC_ALL = 0x10000000;
	private const int GENERIC_WRITE = 0x40000000;
	private const int GENERIC_READ = unchecked((int)0x80000000);

	private const int REPLACE = (int)(FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles
		| FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership) | GENERIC_ALL;

	private const int CHANGE = REPLACE | (int)(FileSystemRights.WriteData | FileSystemRights.AppendData
		| FileSystemRights.WriteAttributes | FileSystemRights.WriteExtendedAttributes) | GENERIC_WRITE;

	private const int READ = (int)FileSystemRights.ReadData | GENERIC_READ;

	/// <summary>Looks at every precondition.</summary>
	/// <param name="separation">The settings of the server.</param>
	/// <param name="mostFiles">How many files of the application and the runtime are looked at before the check gives up.</param>
	/// <returns>One message for each precondition that does not hold; empty when all do.</returns>
	public static IReadOnlyList<string> Check(SshServerSeparationOptions separation, int mostFiles = MOST_FILES)
	{
		using WindowsIdentity server = WindowsIdentity.GetCurrent();

		return Check(separation, server.User!, SshNetworkLauncherRuntime.Root(), mostFiles);
	}

	/// <summary>Looks at every precondition, with the account of the server and the runtime folder given.</summary>
	/// <param name="separation">The settings of the server.</param>
	/// <param name="server">The account the server runs as.</param>
	/// <param name="runtimeRoot">What the process gets as <c>DOTNET_ROOT</c>, or <see langword="null"/> for nothing.</param>
	/// <param name="mostFiles">How many files are looked at before the check gives up.</param>
	/// <returns>One message for each precondition that does not hold; empty when all do.</returns>
	public static IReadOnlyList<string> Check(
		SshServerSeparationOptions separation,
		SecurityIdentifier server,
		string? runtimeRoot,
		int mostFiles = MOST_FILES)
	{
		ArgumentNullException.ThrowIfNull(separation);
		ArgumentNullException.ThrowIfNull(server);
		List<string> failures = [];

		if (!server.IsWellKnown(WellKnownSidType.LocalSystemSid))
		{
			failures.Add("A separated server has to run as SYSTEM.");
		}

		CheckProgram(separation, runtimeRoot, mostFiles, failures);

		foreach (string key in separation.HostKeyFiles.Concat(separation.AddedKeyFiles).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			CheckKeyFile(key, failures);
		}

		return failures;
	}

	/// <summary>Looks at one file and the folders on the way to it.</summary>
	/// <param name="what">What the file is, for the message.</param>
	/// <param name="path">Its full path.</param>
	/// <param name="forbidden">The rights nobody else may have on the file.</param>
	/// <param name="failures">Gets one message when something does not fit.</param>
	public static void CheckFile(string what, string path, int forbidden, List<string> failures)
	{
		if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
		{
			failures.Add(Missing(what, path));
		}
		else if (FirstLoose(path, forbidden) is { } loose)
		{
			failures.Add(NotProtected(what, loose));
		}
	}

	/// <summary>Looks at one host key file.</summary>
	/// <param name="path">Its full path.</param>
	/// <param name="failures">Gets one message when others than SYSTEM and the administrators can read or change it.</param>
	public static void CheckKeyFile(string path, List<string> failures) => CheckFile("host key file", path, CHANGE | READ, failures);

	/// <summary>Looks at a folder, everything below it and the way to it.</summary>
	/// <param name="what">What the folder holds, for the message.</param>
	/// <param name="folder">Its full path.</param>
	/// <param name="mostFiles">How many entries are looked at before the check gives up.</param>
	/// <param name="failures">Gets one message for the first entry that does not fit.</param>
	public static void CheckTree(string what, string folder, int mostFiles, List<string> failures)
	{
		Stack<string> open = new([folder]);
		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		int left = mostFiles;

		while (open.TryPop(out string? path))
		{
			if (FirstLoose(path, CHANGE) is { } loose)
			{
				failures.Add(NotProtected(what, loose));

				return;
			}

			string at = Followed(path) ?? path;

			if (!Directory.Exists(at) || !seen.Add(at))
			{
				continue;
			}

			try
			{
				foreach (string entry in Directory.EnumerateFileSystemEntries(at))
				{
					if (--left < 0)
					{
						failures.Add(string.Create(CultureInfo.InvariantCulture, $"The folder '{folder}' has too many files to be checked."));

						return;
					}

					open.Push(entry);
				}
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				failures.Add(Missing(what, at));

				return;
			}
		}
	}

	// The program and each file its command line names before the arguments of the role, then their folders and the runtime.
	private static void CheckProgram(SshServerSeparationOptions separation, string? runtimeRoot, int mostFiles, List<string> failures)
	{
		SshNetworkCommand command;

		try
		{
			command = separation.Command ?? SshNetworkCommand.Current();
		}
		catch (InvalidOperationException exception)
		{
			failures.Add(exception.Message);

			return;
		}

		string[] named = [command.Path, .. command.Prefix.Where(File.Exists)];
		int before = failures.Count;

		foreach (string file in named)
		{
			CheckFile("program of the server", file, CHANGE, failures);
		}

		if (failures.Count != before)
		{
			return;
		}

		bool shared = Path.GetFileNameWithoutExtension(named[0]).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
		List<(string What, string Folder)> trees = [.. named.Skip(shared ? 1 : 0).Select(static file => ("file of the application", Path.GetDirectoryName(file)!))];
		trees.Add(("file of the runtime", Path.TrimEndingDirectorySeparator(RuntimeEnvironment.GetRuntimeDirectory())));

		foreach (string? root in new[] { runtimeRoot, shared ? Path.GetDirectoryName(named[0]) : null })
		{
			if (root is not null)
			{
				trees.Add(("file of the runtime", Path.Combine(root, "host")));
				trees.Add(("file of the runtime", Path.Combine(root, "shared")));
			}
		}

		foreach ((string what, string folder) in trees.Distinct().Where(static tree => Directory.Exists(tree.Folder)))
		{
			CheckTree(what, folder, mostFiles, failures);

			if (failures.Count != before)
			{
				return;
			}
		}
	}

	// The rights on the entry itself, then those to replace it on every folder above, through every link on the way.
	private static string? FirstLoose(string path, int forbidden)
	{
		Queue<(string Path, int Forbidden)> ahead = new([(path, forbidden)]);

		// A chain of links is bounded, so that a loop ends.
		for (int looks = 0; ahead.TryDequeue(out (string Path, int Forbidden) entry); looks++)
		{
			if (looks > 64 || !IsProtected(entry.Path, entry.Forbidden))
			{
				return entry.Path;
			}

			if (Followed(entry.Path) is { } target)
			{
				ahead.Enqueue((target, entry.Forbidden));
			}

			if (Path.GetDirectoryName(entry.Path) is { } parent)
			{
				ahead.Enqueue((parent, REPLACE));
			}
		}

		return null;
	}

	private static string? Followed(string path)
	{
		FileSystemInfo entry = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);

		return entry.LinkTarget is null ? null : entry.ResolveLinkTarget(returnFinalTarget: true)?.FullName;
	}

	private static bool IsProtected(string path, int forbidden)
	{
		try
		{
			const AccessControlSections SECTIONS = AccessControlSections.Access | AccessControlSections.Owner;
			FileSystemSecurity security = Directory.Exists(path)
				? new DirectoryInfo(path).GetAccessControl(SECTIONS)
				: new FileInfo(path).GetAccessControl(SECTIONS);

			if (security.GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier owner || !IsTrusted(owner))
			{
				return false;
			}

			foreach (FileSystemAccessRule rule in security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
			{
				// An entry that is only inherited says nothing about this object, whose children are looked at themselves.
				if (rule.AccessControlType == AccessControlType.Allow
					&& (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0
					&& ((int)rule.FileSystemRights & forbidden) != 0
					&& !IsTrusted((SecurityIdentifier)rule.IdentityReference))
				{
					return false;
				}
			}

			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	private static bool IsTrusted(SecurityIdentifier sid) =>
		sid.IsWellKnown(WellKnownSidType.LocalSystemSid)
		|| sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
		|| sid.Value is TRUSTED_INSTALLER or OWNER_RIGHTS;

	private static string Missing(string what, string path) =>
		string.Create(CultureInfo.InvariantCulture, $"The {what} '{path}' is missing or cannot be examined.");

	private static string NotProtected(string what, string path) =>
		string.Create(CultureInfo.InvariantCulture, $"The {what} is not protected: only SYSTEM and the administrators may own, change or replace '{path}'.");
}
