// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.Ssh.Sftp.Server.Tests.Doubles;

/// <summary>
/// A consumer's file system in memory that records each call and lets a test refuse or hold one.
/// </summary>
internal sealed class MemoryFiles : ISshSftpFileSystemProvider, ISshSftpFileSystem
{
	/// <summary>Gets the content of each file by absolute path.</summary>
	public ConcurrentDictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

	public ConcurrentDictionary<string, bool> Folders { get; } = new(StringComparer.Ordinal) { ["/"] = true };

	/// <summary>Gets the calls, each as its name and path.</summary>
	public ConcurrentQueue<string> Calls { get; } = new();

	/// <summary>Gets the resolutions, each with whether a last link was to be followed.</summary>
	public ConcurrentQueue<(string Path, bool Follow)> Resolved { get; } = new();

	/// <summary>Gets the terms of the last open.</summary>
	public SshSftpOpenRequest? LastOpen { get; private set; }

	/// <summary>Gets or sets what a call throws, given its name.</summary>
	public Func<string, Exception?> Fail { get; set; } = _ => null;

	/// <summary>Gets or sets a task that reads wait for.</summary>
	public Task Held { get; set; } = Task.CompletedTask;

	/// <summary>Gets or sets what a write or a removal waits for, given the call as it is recorded.</summary>
	public Func<string, Task> Stall { get; set; } = _ => Task.CompletedTask;

	/// <summary>Gets or sets the size a path answers with where it differs from what an open file says.</summary>
	public Func<string, ulong?> NamedSize { get; set; } = _ => null;

	/// <summary>Gets the files that are listed without a type and whose attributes may not be read.</summary>
	public ConcurrentDictionary<string, bool> Hidden { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the files that are listed without a type and whose attributes fail to be read.</summary>
	public ConcurrentDictionary<string, bool> Broken { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the folders that their parent lists and that cannot be listed themselves.</summary>
	public ConcurrentDictionary<string, bool> Unlistable { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets or sets what a rename fails with after it has made the new name and left the old one.</summary>
	public Exception? HalfRename { get; set; }

	private int _open;
	private int _started;

	/// <summary>Gets the number of files and folders that are open.</summary>
	public int OpenHandles => Volatile.Read(ref _open);

	/// <summary>Gets the number of reads that have started.</summary>
	public int ReadsStarted => Volatile.Read(ref _started);

	public string HomeDirectory => "/";

	public string TemporaryDirectory { get; init; } = "/tmp";

	public ValueTask<ISshSftpFileSystem> OpenAsync(ISshConnection connection, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<ISshSftpFileSystem>(this);

	public ValueTask<string> ResolvePathAsync(string path, bool followFinalLink, CancellationToken cancellationToken = default)
	{
		Record(nameof(ResolvePathAsync), path);
		Resolved.Enqueue((path, followFinalLink));
		List<string> parts = [];

		foreach (string part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
		{
			if (part == ".." && parts.Count > 0)
			{
				parts.RemoveAt(parts.Count - 1);
			}
			else if (part is not ("." or ".."))
			{
				parts.Add(part);
			}
		}

		return ValueTask.FromResult("/" + string.Join('/', parts));
	}

	public ValueTask<string?> FindHomeDirectoryAsync(string userName, CancellationToken cancellationToken = default)
	{
		Record(nameof(FindHomeDirectoryAsync), userName);

		return ValueTask.FromResult<string?>(userName == SftpHost.USER ? "/" : null);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes what it opens, which the handle count shows.")]
	public ValueTask<ISshSftpFile> OpenFileAsync(string path, SshSftpOpenRequest request, CancellationToken cancellationToken = default)
	{
		Record(nameof(OpenFileAsync), path);
		LastOpen = request;

		// It keeps no locks, and says so as the contract asks.
		if ((request.Options & (SshSftpOpenOptions.BlockRead | SshSftpOpenOptions.BlockWrite | SshSftpOpenOptions.BlockDelete)) != 0)
		{
			throw new SshSftpException("No locks.") { Status = SshSftpStatusCode.OperationUnsupported };
		}

		if (request.Disposition is SshSftpOpenDisposition.CreateNew or SshSftpOpenDisposition.CreateOrTruncate)
		{
			Files[path] = [];
		}
		else if (!Files.ContainsKey(path))
		{
			if (request.Disposition is not SshSftpOpenDisposition.OpenOrCreate)
			{
				throw new SshSftpException("No such file.") { Status = SshSftpStatusCode.NoSuchFile };
			}

			Files[path] = [];
		}

		Interlocked.Increment(ref _open);

		return ValueTask.FromResult<ISshSftpFile>(new MemoryFile(this, path, request.Options));
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes what it opens, which the handle count shows.")]
	public ValueTask<ISshSftpDirectory> OpenDirectoryAsync(string path, CancellationToken cancellationToken = default)
	{
		Record(nameof(OpenDirectoryAsync), path);
		Interlocked.Increment(ref _open);

		return ValueTask.FromResult<ISshSftpDirectory>(new MemoryFolder(this, path));
	}

	public ValueTask<SshSftpAttributes> GetAttributesAsync(string path, CancellationToken cancellationToken = default)
	{
		Record(nameof(GetAttributesAsync), path);

		if (Hidden.ContainsKey(path))
		{
			throw new SshSftpException("Not to be read.") { Status = SshSftpStatusCode.PermissionDenied };
		}

		if (Broken.ContainsKey(path))
		{
			throw new IOException("broken");
		}

		SshSftpAttributes found = Describe(path);

		return ValueTask.FromResult(NamedSize(path) is ulong size ? found with { Size = size } : found);
	}

	public ValueTask SetAttributesAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default)
	{
		if (attributes.Size is ulong size)
		{
			Record("SetSize", path);
			byte[] content = Files[path];
			Array.Resize(ref content, checked((int)size));
			Files[path] = content;
		}

		if (attributes.Permissions is not null)
		{
			Record("SetPermissions", path);
		}

		return ValueTask.CompletedTask;
	}

	public async ValueTask RemoveFileAsync(string path, CancellationToken cancellationToken = default)
	{
		Record(nameof(RemoveFileAsync), path);
		await Stall($"{nameof(RemoveFileAsync)} {path}");
		Files.TryRemove(path, out _);
	}

	public ValueTask CreateDirectoryAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default)
	{
		Record(nameof(CreateDirectoryAsync), path);
		Folders[path] = true;

		return ValueTask.CompletedTask;
	}

	public ValueTask RemoveDirectoryAsync(string path, CancellationToken cancellationToken = default)
	{
		Record(nameof(RemoveDirectoryAsync), path);
		Folders.TryRemove(path, out _);

		return ValueTask.CompletedTask;
	}

	public ValueTask RenameAsync(string oldPath, string newPath, SshSftpRenameOptions options, CancellationToken cancellationToken = default)
	{
		Record(nameof(RenameAsync), oldPath);

		if (HalfRename is Exception half)
		{
			Files[newPath] = Files[oldPath];

			throw half;
		}

		if (Files.TryRemove(oldPath, out byte[]? content))
		{
			Files[newPath] = content;
		}

		return ValueTask.CompletedTask;
	}

	public ValueTask<string> ReadLinkAsync(string path, CancellationToken cancellationToken = default)
	{
		Record(nameof(ReadLinkAsync), path);

		return ValueTask.FromResult("/target");
	}

	public ValueTask CreateSymbolicLinkAsync(string linkPath, string targetPath, CancellationToken cancellationToken = default)
	{
		Record(nameof(CreateSymbolicLinkAsync), linkPath);

		return ValueTask.CompletedTask;
	}

	public ValueTask CreateHardLinkAsync(string newPath, string existingPath, CancellationToken cancellationToken = default)
	{
		Record(nameof(CreateHardLinkAsync), newPath);

		return ValueTask.CompletedTask;
	}

	public ValueTask<SshSftpSpace> GetSpaceAsync(string path, CancellationToken cancellationToken = default)
	{
		Record(nameof(GetSpaceAsync), path);

		return ValueTask.FromResult(new SshSftpSpace());
	}

	// The provider hands out one instance to every session, so a session that ends leaves it as it is.
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	private void Record(string call, string path)
	{
		Calls.Enqueue($"{call} {path}");

		if (Fail(call) is Exception failure)
		{
			throw failure;
		}
	}

	private SshSftpAttributes Describe(string path)
	{
		if (Files.TryGetValue(path, out byte[]? content))
		{
			return new SshSftpAttributes { Type = SshSftpFileType.Regular, Size = (ulong)content.Length };
		}

		return Folders.ContainsKey(path)
			? new SshSftpAttributes { Type = SshSftpFileType.Directory }
			: throw new SshSftpException("No such file.") { Status = SshSftpStatusCode.NoSuchFile };
	}

	private sealed class MemoryFile(MemoryFiles owner, string path, SshSftpOpenOptions options) : ISshSftpFile
	{
		public async ValueTask<int> ReadAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref owner._started);
			owner.Record(nameof(ReadAsync), path);
			await owner.Held.WaitAsync(cancellationToken);

			byte[] content = owner.Files[path];
			int length = (int)Math.Clamp(content.Length - offset, 0, buffer.Length);

			if (length > 0)
			{
				content.AsSpan((int)offset, length).CopyTo(buffer.Span);
			}

			return length;
		}

		public async ValueTask WriteAsync(long offset, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
		{
			owner.Record(nameof(WriteAsync), path);
			await owner.Stall($"{nameof(WriteAsync)} {path}");

			// What is written to a file that was removed meanwhile is gone with it.
			if (!owner.Files.TryGetValue(path, out byte[]? content))
			{
				return;
			}

			Array.Resize(ref content, Math.Max(content.Length, checked((int)offset + data.Length)));
			data.Span.CopyTo(content.AsSpan((int)offset));
			owner.Files[path] = content;
		}

		public ValueTask<SshSftpAttributes> GetAttributesAsync(CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(owner.Describe(path));

		public ValueTask SetAttributesAsync(SshSftpAttributes attributes, CancellationToken cancellationToken = default) =>
			owner.SetAttributesAsync(path, attributes, cancellationToken);

		public ValueTask LockAsync(long offset, long length, SshSftpLockModes modes, CancellationToken cancellationToken = default) =>
			throw new SshSftpException("This file system has no locks.") { Status = SshSftpStatusCode.OperationUnsupported };

		public ValueTask UnlockAsync(long offset, long length, CancellationToken cancellationToken = default) =>
			throw new SshSftpException("This file system has no locks.") { Status = SshSftpStatusCode.OperationUnsupported };

		public ValueTask DisposeAsync()
		{
			if ((options & SshSftpOpenOptions.DeleteOnClose) != 0)
			{
				owner.Files.TryRemove(path, out _);
			}

			Interlocked.Decrement(ref owner._open);

			return ValueTask.CompletedTask;
		}
	}

	private sealed class MemoryFolder(MemoryFiles owner, string path) : ISshSftpDirectory
	{
		public async IAsyncEnumerable<SshSftpEntry> ReadEntriesAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
		{
			await Task.CompletedTask;

			// Not recorded as a call: a listing is read after its folder was opened.
			if (owner.Fail(nameof(ReadEntriesAsync)) is Exception failure)
			{
				throw failure;
			}

			if (owner.Unlistable.ContainsKey(path))
			{
				throw new IOException("broken");
			}

			string prefix = path.TrimEnd('/') + "/";

			foreach (string folder in owner.Unlistable.Keys.Where(name => name.StartsWith(prefix, StringComparison.Ordinal)))
			{
				yield return new SshSftpEntry(folder[prefix.Length..], new SshSftpAttributes { Type = SshSftpFileType.Directory });
			}

			foreach (string file in owner.Files.Keys.Where(name => name.StartsWith(prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
			{
				yield return new SshSftpEntry(file[prefix.Length..], owner.Hidden.ContainsKey(file) || owner.Broken.ContainsKey(file) ? new SshSftpAttributes() : owner.Describe(file));
			}
		}

		public ValueTask DisposeAsync()
		{
			Interlocked.Decrement(ref owner._open);

			return ValueTask.CompletedTask;
		}
	}
}
