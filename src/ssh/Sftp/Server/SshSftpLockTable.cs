// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>The advisory byte range locks of the sessions of one file system provider.</summary>
/// <remarks>
/// <para>
/// A file is told apart by its place on the disk, so that two names of it are one file. A range that overlaps a granted
/// one is refused, whoever holds that. The locks bind those who ask for one through this server and no other program.
/// The ranges of one holder, of one file and of all files are bounded.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-13 section 8.8.
/// </para>
/// </remarks>
internal sealed class SshSftpLockTable
{
	/// <summary>The most ranges one handle holds, so that it cannot fill the memory with them.</summary>
	public const int MOST_OF_ONE_HOLDER = 1024;

	/// <summary>The most ranges one file has, each of which a further one is compared with.</summary>
	public const int MOST_OF_ONE_FILE = 4096;

	/// <summary>The most ranges of all files.</summary>
	public const int MOST_AT_ALL = 65536;

	private readonly Lock _gate = new();
	private readonly Dictionary<(ulong Volume, ulong File), List<Held>> _files = [];
	private int _count;

	/// <summary>Locks a range.</summary>
	/// <param name="file">The place of the file.</param>
	/// <param name="holder">What the lock belongs to.</param>
	/// <param name="offset">Where the range starts.</param>
	/// <param name="length">Its length; 0 for all up to the end of the file.</param>
	/// <param name="size">The size of the file now.</param>
	/// <exception cref="SshSftpException">Thrown when the range is not to be had.</exception>
	public void Add((ulong Volume, ulong File) file, object holder, long offset, long length, long size)
	{
		// Draft 13 section 8.8.1 defines a length of 0 as up to the current end of the file, so what is appended after the
		// lock was granted is no part of it.
		long end = length == 0 ? Math.Max(offset, size) : offset + length;

		lock (_gate)
		{
			List<Held> held = _files.TryGetValue(file, out List<Held>? known) ? known : [];

			if (_count >= MOST_AT_ALL
				|| held.Count >= MOST_OF_ONE_FILE
				|| held.Exists(range => offset < range.End && range.Offset < end)
				|| held.Count(range => ReferenceEquals(range.Holder, holder)) >= MOST_OF_ONE_HOLDER)
			{
				throw SshSftpDiskFailure.Of(SshSftpStatusCode.ByteRangeLockRefused);
			}

			held.Add(new Held(holder, offset, length, end));
			_files[file] = held;
			_count++;
		}
	}

	/// <summary>Releases the lock of a holder that was taken with the same offset and length.</summary>
	/// <param name="file">The place of the file.</param>
	/// <param name="holder">What the lock belongs to.</param>
	/// <param name="offset">Where the range starts.</param>
	/// <param name="length">The length that was asked for.</param>
	/// <exception cref="SshSftpException">Thrown when there is no such lock.</exception>
	public void Remove((ulong Volume, ulong File) file, object holder, long offset, long length)
	{
		lock (_gate)
		{
			int index = _files.TryGetValue(file, out List<Held>? held)
				? held.FindIndex(range => ReferenceEquals(range.Holder, holder) && range.Offset == offset && range.Length == length)
				: -1;

			if (index < 0)
			{
				throw SshSftpDiskFailure.Of(SshSftpStatusCode.NoMatchingByteRangeLock);
			}

			held!.RemoveAt(index);
			_count--;
			Forget(file, held);
		}
	}

	/// <summary>Releases every lock of a holder.</summary>
	/// <param name="file">The place of the file.</param>
	/// <param name="holder">What the locks belong to.</param>
	public void Release((ulong Volume, ulong File) file, object holder)
	{
		lock (_gate)
		{
			if (_files.TryGetValue(file, out List<Held>? held))
			{
				_count -= held.RemoveAll(range => ReferenceEquals(range.Holder, holder));
				Forget(file, held);
			}
		}
	}

	private void Forget((ulong Volume, ulong File) file, List<Held> held)
	{
		if (held.Count == 0)
		{
			_ = _files.Remove(file);
		}
	}

	private readonly record struct Held(object Holder, long Offset, long Length, long End);
}
