// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>What has to hold on a system before a separated server starts on it.</summary>
/// <remarks>
/// <para>
/// The server runs as root; the service account exists and is unprivileged; the PAM service file of the server is there,
/// without which the PAM library takes the service <c>other</c> (pam.conf(5)); and what a network process is made of
/// belongs to root and can be written by nobody else: the program, every file of the application folder and of the
/// folders of the .NET runtime, the PAM service file and the named host key files. The same holds for every folder on
/// the way to each of them, through every symbolic link on that way. Since root owns them, the service account owns none
/// of them. Owners, rights and types are those of statx(2) (inode(7)); links are read with readlink(2). Access control
/// lists are not looked at.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal static partial class SshLinuxPreconditions
{
	/// <summary>Where the PAM service files of the administrator are (pam.conf(5)).</summary>
	public const string PAM_FOLDER = "/etc/pam.d";

	/// <summary>More than the files of an application and of its runtime.</summary>
	public const int MOST_FILES = 50_000;

	// linux/fcntl.h and linux/stat.h: the fields type, mode and owner, and the types of inode(7).
	private const int AT_FDCWD = -100;
	private const int AT_SYMLINK_NOFOLLOW = 0x100;
	private const uint STATX_NEEDED = 0x1 | 0x2 | 0x8;
	private const int STATX_LENGTH = 256;
	private const int S_IFMT = 0xF000;
	private const int S_IFDIR = 0x4000;
	private const int S_IFREG = 0x8000;
	private const int S_IFLNK = 0xA000;

	// As many links as the kernel follows on one path (path_resolution(7)).
	private const int MOST_LINKS = 40;

	private const UnixFileMode WRITABLE = UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;
	private const UnixFileMode OTHERS = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
		| UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

	/// <summary>Looks at every precondition.</summary>
	/// <param name="separation">The settings of the server.</param>
	/// <param name="mostFiles">How many files of the application and the runtime are looked at before the check gives up.</param>
	/// <returns>One message for each precondition that does not hold; empty when all do.</returns>
	public static IReadOnlyList<string> Check(SshServerSeparationOptions separation, int mostFiles = MOST_FILES) =>
		Check(separation, SshNetworkLauncherRuntime.Root(), mostFiles);

	/// <summary>Looks at every precondition, with the runtime folder a network process is told of given.</summary>
	/// <param name="separation">The settings of the server.</param>
	/// <param name="runtimeRoot">What the process gets as <c>DOTNET_ROOT</c>, or <see langword="null"/> for nothing.</param>
	/// <param name="mostFiles">How many files are looked at before the check gives up.</param>
	/// <returns>One message for each precondition that does not hold; empty when all do.</returns>
	public static IReadOnlyList<string> Check(SshServerSeparationOptions separation, string? runtimeRoot, int mostFiles = MOST_FILES)
	{
		ArgumentNullException.ThrowIfNull(separation);
		List<string> failures = [];

		if (!Environment.IsPrivilegedProcess)
		{
			failures.Add("A separated server has to run as root.");
		}

		CheckAccount(separation, failures);
		CheckPam(separation.PamService, failures);

		// Also one that is not there: whoever can make it later chooses what the network process runs.
		if (runtimeRoot is not null)
		{
			CheckFolder("folder of the runtime", runtimeRoot, failures);
		}

		CheckProgram(separation, runtimeRoot, mostFiles, failures);

		foreach (string key in separation.HostKeyFiles.Concat(separation.KeyFilesByName.Values).Distinct(StringComparer.Ordinal))
		{
			CheckFile("host key file", key, OTHERS, failures);
		}

		return failures;
	}

	private static void CheckAccount(SshServerSeparationOptions separation, List<string> failures)
	{
		if (string.IsNullOrWhiteSpace(separation.ServiceAccount))
		{
			failures.Add("A separated server needs the name of a service account.");

			return;
		}

		try
		{
			_ = SshLinuxAccount.Of(separation);
		}
		catch (InvalidOperationException exception)
		{
			failures.Add(exception.Message);
		}
	}

	private static void CheckPam(string service, List<string> failures)
	{
		if (string.IsNullOrWhiteSpace(service) || service is "." or ".." || Path.GetFileName(service) != service)
		{
			failures.Add("The name of the PAM service of a separated server is not a file name.");

			return;
		}

		CheckFile("PAM service file", Path.Combine(PAM_FOLDER, service), WRITABLE, failures);
	}

	// The program and each file its command line names before the arguments of the role (the assembly of "dotnet
	// app.dll"), then everything beside them and the runtime.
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
			CheckFile("program of the server", file, WRITABLE, failures);
		}

		// The folders of a program that already failed would only repeat it.
		if (failures.Count == before)
		{
			// Where the links lead: the runtime takes the folders of the files themselves.
			CheckTrees([.. named.Select(static file => Look(file)?.Target ?? file)], runtimeRoot, mostFiles, failures);
		}
	}

	// The application folder is that of the program, or of the assembly when the program is dotnet. The runtime is what
	// this process runs on, what the network process is told to use and what lies beside dotnet.
	private static void CheckTrees(string[] named, string? runtimeRoot, int mostFiles, List<string> failures)
	{
		bool shared = Path.GetFileName(named[0]) == "dotnet";
		List<(string What, string Folder)> trees = [.. named.Skip(shared ? 1 : 0).Select(static file => ("file of the application", Path.GetDirectoryName(file)!))];
		trees.Add(("file of the runtime", RuntimeEnvironment.GetRuntimeDirectory()));

		foreach (string? root in new[] { runtimeRoot, shared ? Path.GetDirectoryName(named[0]) : null })
		{
			if (root is not null)
			{
				trees.Add(("file of the runtime", Path.Combine(root, "host")));
				trees.Add(("file of the runtime", Path.Combine(root, "shared")));
			}
		}

		HashSet<string> seen = new(StringComparer.Ordinal);
		int left = mostFiles;

		foreach ((string what, string folder) in trees.Where(static tree => Directory.Exists(tree.Folder)))
		{
			if (FirstFailure(what, Path.TrimEndingDirectorySeparator(folder), seen, ref left) is { } failure)
			{
				failures.Add(failure);

				return;
			}
		}
	}

	// One message is enough for a folder and what is below it: the first that does not fit.
	private static string? FirstFailure(string what, string folder, HashSet<string> seen, ref int left)
	{
		Stack<string> open = new([folder]);

		while (open.TryPop(out string? path))
		{
			if (Look(path) is not { } found)
			{
				// What went away meanwhile was taken away by root, who alone can change the folders.
				if (Directory.GetParent(path) is { Exists: true } && !Path.Exists(path) && new FileInfo(path).LinkTarget is null)
				{
					continue;
				}

				return Missing(what, path);
			}

			if (found.Loose is { } loose)
			{
				return LooseFolder(loose, what);
			}

			if (found.Owner != 0 || (found.Mode & WRITABLE) != 0)
			{
				return NotProtected(what, path);
			}

			if (found.Type != S_IFDIR || !seen.Add(found.Target))
			{
				continue;
			}

			try
			{
				foreach (string entry in Directory.EnumerateFileSystemEntries(found.Target))
				{
					if (--left < 0)
					{
						return string.Create(CultureInfo.InvariantCulture, $"The folder '{folder}' has too many files to be checked.");
					}

					open.Push(entry);
				}
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				return Missing(what, path);
			}
		}

		return null;
	}

	private static void CheckFile(string what, string path, UnixFileMode forbidden, List<string> failures)
	{
		if (!Path.IsPathFullyQualified(path) || Look(path) is not { } file)
		{
			failures.Add(Missing(what, path));

			return;
		}

		if (file.Loose is { } folder)
		{
			failures.Add(LooseFolder(folder, what));
		}

		if (file.Type != S_IFREG)
		{
			failures.Add(string.Create(CultureInfo.InvariantCulture, $"The {what} '{path}' is not a regular file."));
		}
		else if (file.Owner != 0 || (file.Mode & forbidden) != 0)
		{
			failures.Add(NotProtected(what, path));
		}
	}

	internal static void CheckFolder(string what, string path, List<string> failures)
	{
		if (!Path.IsPathFullyQualified(path) || Look(path) is not { } folder)
		{
			failures.Add(Missing(what, path));
		}
		else if (folder.Loose is { } loose)
		{
			failures.Add(LooseFolder(loose, what));
		}
		else if (folder.Type != S_IFDIR || folder.Owner != 0 || (folder.Mode & WRITABLE) != 0)
		{
			failures.Add(NotProtected(what, path));
		}
	}

	private static string Missing(string what, string path) =>
		string.Create(CultureInfo.InvariantCulture, $"The {what} '{path}' is missing or cannot be examined.");

	private static string NotProtected(string what, string path) =>
		string.Create(CultureInfo.InvariantCulture, $"The {what} '{path}' is not protected: it has to belong to root, with the rights of others limited.");

	private static string LooseFolder(string folder, string what) =>
		string.Create(CultureInfo.InvariantCulture, $"The folder '{folder}' of the {what} is not protected: it has to belong to root and be writable by nobody else.");

	// Goes the way the kernel goes (path_resolution(7)): component by component, through every link, so that each folder
	// in which a name of the way is looked up is seen. Gives what is at the end, and the first of those folders that others
	// than root can change.
	private static Found? Look(string path)
	{
		Stack<string> ahead = new();
		Push(ahead, path);
		string at = "/";
		string? loose = null;
		int links = 0;

		if (Examine(at) is not { } end)
		{
			return null;
		}

		while (ahead.TryPop(out string? name))
		{
			if (end.Type != S_IFDIR)
			{
				return null;
			}

			if (end.Owner != 0 || (end.Mode & WRITABLE) != 0)
			{
				loose ??= at;
			}

			if (name == "..")
			{
				at = Path.GetDirectoryName(at) ?? "/";
			}
			else
			{
				string next = Path.Combine(at, name);

				if (Examine(next) is not { } status)
				{
					return null;
				}

				if (status.Type != S_IFLNK)
				{
					at = next;
					end = status;

					continue;
				}

				if (++links > MOST_LINKS || new FileInfo(next).LinkTarget is not { Length: > 0 } target)
				{
					return null;
				}

				Push(ahead, target);
				at = target[0] == '/' ? "/" : at;
			}

			if (Examine(at) is not { } folder)
			{
				return null;
			}

			end = folder;
		}

		return new Found(at, end.Owner, end.Mode, end.Type, loose);
	}

	// The last component first onto the stack, so that the first comes off first.
	private static void Push(Stack<string> ahead, string path)
	{
		string[] names = path.Split('/', StringSplitOptions.RemoveEmptyEntries);

		for (int i = names.Length - 1; i >= 0; i--)
		{
			if (names[i] != ".")
			{
				ahead.Push(names[i]);
			}
		}
	}

	// struct statx: the mask at 0, the owner at 20, the mode with the type at 28, in the byte order of the processor.
	private static (uint Owner, UnixFileMode Mode, int Type)? Examine(string path)
	{
		Span<byte> status = stackalloc byte[STATX_LENGTH];

		if (Statx(AT_FDCWD, path, AT_SYMLINK_NOFOLLOW, STATX_NEEDED, status) != 0 || (MemoryMarshal.Read<uint>(status) & STATX_NEEDED) != STATX_NEEDED)
		{
			return null;
		}

		ushort mode = MemoryMarshal.Read<ushort>(status[28..]);

		return (MemoryMarshal.Read<uint>(status[20..]), (UnixFileMode)(mode & 0x1FF), mode & S_IFMT);
	}

	[LibraryImport("libc", EntryPoint = "statx", StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int Statx(int folder, string path, int flags, uint mask, Span<byte> status);

	private readonly record struct Found(string Target, uint Owner, UnixFileMode Mode, int Type, string? Loose);
}
