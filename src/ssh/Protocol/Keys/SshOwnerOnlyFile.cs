// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>Files that only their owner can read, written so that a reader always sees a complete one.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshOwnerOnlyFile
{
	// ERROR_SHARING_VIOLATION and ERROR_LOCK_VIOLATION of Windows, as .NET reports them.
	private const int SHARING_VIOLATION = unchecked((int)0x80070020);
	private const int LOCK_VIOLATION = unchecked((int)0x80070021);

	// EWOULDBLOCK, which .NET reports as it is when the lock of a file is taken: 11 on Linux (asm-generic/errno.h, as
	// EAGAIN of asm-generic/errno-base.h), 35 on macOS and BSD, whose headers were not at hand to check it.
	private const int WOULD_BLOCK_LINUX = 11;
	private const int WOULD_BLOCK_BSD = 35;

	// How long to wait for a file that another process has open in a way that shuts this one out.
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	/// <summary>Opens a file for reading and writing; one it creates is for its owner only.</summary>
	public static FileStream Open(string path, FileMode mode, FileShare share)
	{
		if (OperatingSystem.IsWindows())
		{
			return OpenOnWindows(path, mode, share);
		}

		return new FileStream(path, new FileStreamOptions
		{
			Mode = mode,
			Access = FileAccess.ReadWrite,
			Share = share,
			UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
		});
	}

	/// <summary>Puts new content in the place of a file: a new file in the same folder, renamed over the old one.</summary>
	/// <remarks>
	/// The new file is flushed to disk, the folder is not. After a crash the rename can be lost; the file then holds the
	/// old content, complete.
	/// </remarks>
	public static async Task ReplaceAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
	{
		string temporary = $"{path}.{System.IO.Path.GetRandomFileName()}.tmp";

		try
		{
			FileStream stream = Open(temporary, FileMode.CreateNew, FileShare.None);

			await using (stream.ConfigureAwait(false))
			{
				await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
#pragma warning disable CA1849 // FlushAsync does not reach the disk; this overload does.
				stream.Flush(flushToDisk: true);
#pragma warning restore CA1849
			}

			await RetryAsync(
				() =>
				{
					File.Move(temporary, path, overwrite: true);

					return true;
				},
				cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// Gone after a successful rename; left over only after a failure.
			if (File.Exists(temporary))
			{
				File.Delete(temporary);
			}
		}
	}

	/// <summary>Reads a stream to its end, and no further than one byte past a limit.</summary>
	/// <returns>The content, or <see langword="null"/> when it is larger than the limit.</returns>
	public static async Task<ArrayBufferWriter<byte>?> ReadBoundedAsync(Stream stream, int maximum, CancellationToken cancellationToken)
	{
		ArrayBufferWriter<byte> content = new();
		int read;

		do
		{
			// One byte past the limit is enough to know that the content is over it.
			int wanted = (int)Math.Min(8192, (long)maximum + 1 - content.WrittenCount);
			read = await stream.ReadAsync(content.GetMemory(wanted)[..wanted], cancellationToken).ConfigureAwait(false);
			content.Advance(read);

			if (content.WrittenCount > maximum)
			{
				return null;
			}
		}
		while (read > 0);

		return content;
	}

	/// <summary>Repeats a file operation while another holder of the file is in its way.</summary>
	public static async Task<T> RetryAsync<T>(Func<T> operation, CancellationToken cancellationToken)
	{
		long start = Stopwatch.GetTimestamp();

		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();

			try
			{
				return operation();
			}
			catch (Exception exception) when (IsContention(exception) && Stopwatch.GetElapsedTime(start) < _patience)
			{
				await Task.Delay(20, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	// Windows reports a file that is being replaced as access denied; elsewhere that means a lack of rights.
	private static bool IsContention(Exception exception) => exception switch
	{
		IOException failure => OperatingSystem.IsWindows()
			? failure.HResult is SHARING_VIOLATION or LOCK_VIOLATION
			: failure.HResult == (OperatingSystem.IsLinux() ? WOULD_BLOCK_LINUX : WOULD_BLOCK_BSD),
		UnauthorizedAccessException => OperatingSystem.IsWindows(),
		_ => false,
	};

	[SupportedOSPlatform("windows")]
	private static FileStream OpenOnWindows(string path, FileMode mode, FileShare share)
	{
		using WindowsIdentity identity = WindowsIdentity.GetCurrent();
		FileSecurity security = new();
		security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		security.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl, AccessControlType.Allow));

		return new FileInfo(path).Create(mode, FileSystemRights.Read | FileSystemRights.Write, share, 4096, FileOptions.None, security);
	}
}
