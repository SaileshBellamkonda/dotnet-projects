// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.AccessControl;

namespace GoldBull.NetTiller.Core.Files;

// How a local file or directory is made to refuse: file modes on Unix, sharing modes, byte range locks and deny entries on Windows.
public sealed partial class FileTransferServiceLocalFileTests
{
	// Until disposed, the file cannot be opened for reading.
	private static IDisposable RefuseToRead(string file)
	{
		if (OperatingSystem.IsWindows())
		{
			return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
		}

		File.SetUnixFileMode(file, UnixFileMode.None);
		bool read = false;
		try
		{
			using (File.OpenRead(file))
			{
				read = true;
			}
		}
		catch (UnauthorizedAccessException ex)
		{
			_ = ex;
		}

		if (read)
		{
			File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
			Assert.Skip("The process may read a file without permission (it runs as a privileged user).");
		}

		return new Restoration(() =>
		{
			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
			}
		});
	}

	// Until disposed, no file can be created in the directory.
	private static IDisposable RefuseToWrite(string directory)
	{
		if (OperatingSystem.IsWindows())
		{
			return DeniedAccess.ToDirectory(directory, FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories);
		}

		SkipUnlessModeRefusesToWrite(directory);
		return ReadOnlyMode(directory);
	}

	// Until disposed, the files that are in the directory now cannot be removed.
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned restoration disposes them.")]
	private static Restoration RefuseToRemove(string directory)
	{
		if (!OperatingSystem.IsWindows())
		{
			return ReadOnlyMode(directory);
		}

		DeniedAccess[] denied =
		[
			.. Directory.GetFiles(directory).Select(static file => DeniedAccess.ToFile(file, FileSystemRights.Delete)),
			DeniedAccess.ToDirectory(directory, FileSystemRights.DeleteSubdirectoriesAndFiles),
		];
		return new Restoration(() =>
		{
			foreach (DeniedAccess one in denied)
			{
				one.Dispose();
			}
		});
	}

	private static Restoration ReadOnlyMode(string directory)
	{
		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		}

		return new Restoration(() =>
		{
			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(directory, OWNER_ALL);
			}
		});
	}

	private static void SkipUnlessModeRefusesToWrite(string directory)
	{
		if (OperatingSystem.IsWindows())
		{
			return;
		}

		string probe = Path.Combine(directory, "probe.tmp");
		File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		bool written = false;
		try
		{
			File.WriteAllBytes(probe, []);
			written = true;
		}
		catch (UnauthorizedAccessException ex)
		{
			_ = ex;
		}

		File.SetUnixFileMode(directory, OWNER_ALL);
		if (written)
		{
			File.Delete(probe);
			Assert.Skip("The process may write into a directory without permission (it runs as a privileged user).");
		}
	}

	// A file that opens and then fails to read: the memory of the process on Linux, a file with a locked range on Windows.
	private static FileStream? UnreadableContent(TempDirectory root, out string transferRoot, out string name)
	{
		Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsWindows(), "No file that opens and fails to read is known here.");
		if (!OperatingSystem.IsWindows())
		{
			(transferRoot, name) = (UNREADABLE_ROOT, UNREADABLE_FILE);
			return null;
		}

		(transferRoot, name) = (root.Path, "image.bin");
		string local = root.WriteFile(name, _image);

		// The sharing mode of the service allows readers only, so the lock is held by a reader
		FileStream holder = new(local, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		holder.Lock(0, holder.Length);
		return holder;
	}

	private sealed class Restoration(Action restore) : IDisposable
	{
		public void Dispose() => restore();
	}
}
