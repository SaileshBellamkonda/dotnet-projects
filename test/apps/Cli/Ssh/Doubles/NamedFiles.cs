// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace GoldBull.Apps.Cli.Ssh.Doubles;

/// <summary>
/// A file system whose one folder lists the names it is given, whatever they hold, and whose files all read the same.
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns what it opens.")]
internal sealed class NamedFiles(params IReadOnlyList<string> names) : ISshSftpFileSystemProvider, ISshSftpFileSystem
{
	public const string FOLDER = "/drop";

	private static readonly byte[] Content = "content"u8.ToArray();

	public string HomeDirectory => "/";

	public string TemporaryDirectory => "/tmp";

	public ValueTask<ISshSftpFileSystem> OpenAsync(ISshConnection connection, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<ISshSftpFileSystem>(this);

	public ValueTask<string> ResolvePathAsync(string path, bool followFinalLink, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(path is "." or "" ? "/" : path);

	public ValueTask<string?> FindHomeDirectoryAsync(string userName, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<string?>("/");

	public ValueTask<SshSftpAttributes> GetAttributesAsync(string path, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(path is "/" or FOLDER ? Folder() : FileAttributes());

	public ValueTask<ISshSftpDirectory> OpenDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<ISshSftpDirectory>(new Listing(names));

	public ValueTask<ISshSftpFile> OpenFileAsync(string path, SshSftpOpenRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<ISshSftpFile>(new ReadOnlyFile());

	public ValueTask SetAttributesAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	public ValueTask RemoveFileAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask CreateDirectoryAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	public ValueTask RemoveDirectoryAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask RenameAsync(string oldPath, string newPath, SshSftpRenameOptions options, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	public ValueTask<string> ReadLinkAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask CreateSymbolicLinkAsync(string linkPath, string targetPath, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	public ValueTask CreateHardLinkAsync(string newPath, string existingPath, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	public ValueTask<SshSftpSpace> GetSpaceAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	private static SshSftpAttributes Folder() => new() { Type = SshSftpFileType.Directory, Permissions = 0x1ED };

	private static SshSftpAttributes FileAttributes() => new() { Type = SshSftpFileType.Regular, Size = (ulong)Content.Length, Permissions = 0x1A4 };

	private sealed class Listing(IReadOnlyList<string> names) : ISshSftpDirectory
	{
		public async IAsyncEnumerable<SshSftpEntry> ReadEntriesAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
		{
			await Task.CompletedTask.ConfigureAwait(false);

			foreach (string name in names)
			{
				cancellationToken.ThrowIfCancellationRequested();

				yield return new SshSftpEntry(name, FileAttributes());
			}
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class ReadOnlyFile : ISshSftpFile
	{
		public ValueTask<int> ReadAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			int length = (int)Math.Clamp(Content.Length - offset, 0, buffer.Length);
			Content.AsMemory((int)Math.Min(offset, Content.Length), length).CopyTo(buffer);

			return ValueTask.FromResult(length);
		}

		public ValueTask<SshSftpAttributes> GetAttributesAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(FileAttributes());

		public ValueTask WriteAsync(long offset, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();

		public ValueTask SetAttributesAsync(SshSftpAttributes attributes, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();

		public ValueTask LockAsync(long offset, long length, SshSftpLockModes modes, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();

		public ValueTask UnlockAsync(long offset, long length, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
