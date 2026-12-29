// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>What has to hold of a local file or folder before it is trusted.</summary>
internal static class LocalFiles
{
	/// <summary>Refuses a file that its group or others can write; on Windows nothing is checked.</summary>
	/// <param name="file">The open file, so that what is judged is what is read.</param>
	/// <exception cref="IOException">Thrown when the file can be written by others.</exception>
	public static void RefuseWritableByOthers(FileStream file)
	{
		if (!OperatingSystem.IsWindows()
			&& (File.GetUnixFileMode(file.SafeFileHandle) & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
		{
			throw new IOException($"'{file.Name}' can be written by its group or by others. Take that right away.");
		}
	}

	/// <summary>Refuses a file that its group or others can read or write, as a private key is; on Windows nothing is checked.</summary>
	/// <param name="file">The open file, so that what is judged is what is read.</param>
	/// <exception cref="IOException">Thrown when others have access to the file.</exception>
	public static void RefuseOpenToOthers(FileStream file)
	{
		const UnixFileMode OTHERS = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite;

		if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(file.SafeFileHandle) & OTHERS) != 0)
		{
			throw new IOException($"'{file.Name}' can be read or written by its group or by others. Take those rights away.");
		}
	}

	/// <summary>Gets a value that indicates whether a file is in a folder or below it, every link followed.</summary>
	/// <param name="file">The full path of the file.</param>
	/// <param name="folder">The full path of the folder.</param>
	/// <returns><see langword="true"/> when it is.</returns>
	/// <exception cref="IOException">Thrown when a link cannot be followed.</exception>
	public static bool IsBelow(string file, string folder)
	{
		string root = RealPath(folder);

		return RealPath(file).StartsWith(
			Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar,
			OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
	}

	private static string RealPath(string path)
	{
		string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
		string real = Path.GetPathRoot(full)!;

		foreach (string part in full[real.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
		{
			real = Path.Combine(real, part);
			FileSystemInfo entry = Directory.Exists(real) ? new DirectoryInfo(real) : new FileInfo(real);

			if (entry.LinkTarget is not null && entry.ResolveLinkTarget(returnFinalTarget: true) is { } target)
			{
				// The target can lie behind links of its own.
				real = RealPath(target.FullName);
			}
		}

		return real;
	}
}
