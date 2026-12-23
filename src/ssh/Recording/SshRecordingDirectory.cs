// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace GoldBull.Ssh.Recording;

/// <summary>
/// Keeps the parts of recordings as files of one directory.
/// </summary>
/// <remarks>
/// <para>
/// Files are created with access for the account of the process alone: mode 600 on Unix, and on Windows an access list
/// with that account only. A directory that is created gets the same, with mode 700; one that exists is left as it is,
/// and should be open to that account only. On Unix a server warns at start-up about one that group or other accounts
/// can use; on Windows its access list is not looked at. A name that is not a plain file name in the directory is refused.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshRecordingDirectory : ISshRecordingStorage
{
	private readonly string _path;

	/// <summary>Initializes a new instance of the <see cref="SshRecordingDirectory"/> class.</summary>
	/// <param name="path">The directory, which is created when it is missing.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty.</exception>
	public SshRecordingDirectory(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		_path = Path.GetFullPath(path);
	}

	/// <inheritdoc/>
	public async ValueTask VerifyAsync(CancellationToken cancellationToken = default)
	{
		string probe = Path.Combine(_path, ".probe-" + Path.GetRandomFileName());

		// A file is created and removed, as a part would be.
		try
		{
			CreateFolder();
			FileStream file = Create(probe);
			await file.DisposeAsync().ConfigureAwait(false);
			File.Delete(probe);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new SshRecordingException($"Recordings cannot be written to the directory '{_path}'.", exception);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is not a plain file name.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the stream.")]
	public ValueTask<Stream> CreatePartAsync(string name, CancellationToken cancellationToken = default)
	{
		string path = PathOf(name);
		CreateFolder();

		return ValueTask.FromResult<Stream>(Create(path));
	}

	/// <inheritdoc/>
	public IAsyncEnumerable<string> ListPartsAsync(CancellationToken cancellationToken = default)
	{
		IEnumerable<string> names = Directory.Exists(_path)
			? Directory.EnumerateFiles(_path, "*" + SshRecordingFormat.FILE_EXTENSION).Select(static file => Path.GetFileName(file))
			: [];

		return names.ToAsyncEnumerable();
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is not a plain file name.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the stream.")]
	public ValueTask<Stream> OpenPartAsync(string name, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<Stream>(new FileStream(PathOf(name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous));

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is not a plain file name.</exception>
	public ValueTask DeletePartAsync(string name, CancellationToken cancellationToken = default)
	{
		File.Delete(PathOf(name));

		return ValueTask.CompletedTask;
	}

	// The mode of a directory that group or other accounts can use; null for any other, and on Windows.
	internal (string Path, UnixFileMode Mode)? OpenToOthers()
	{
		const UnixFileMode OTHERS = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
			| UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

		if (OperatingSystem.IsWindows())
		{
			return null;
		}

		UnixFileMode mode = File.GetUnixFileMode(_path);

		return (mode & OTHERS) == 0 ? null : (_path, mode);
	}

	private string PathOf(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		if (name is "." or ".." || Path.GetFileName(name) != name || name.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
		{
			throw new ArgumentException("The name of a part is a file name without folders.", nameof(name));
		}

		return Path.Combine(_path, name);
	}

	private void CreateFolder()
	{
		if (!OperatingSystem.IsWindows())
		{
			_ = Directory.CreateDirectory(_path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
		else if (!Directory.Exists(_path))
		{
			CreateWindowsFolder();
		}
	}

	// Unbuffered, so that what is written is with the system when the write completes.
	private static FileStream Create(string path) => OperatingSystem.IsWindows()
		? CreateWindowsFile(path)
		: new FileStream(path, new FileStreamOptions
		{
			Mode = FileMode.CreateNew,
			Access = FileAccess.Write,
			Share = FileShare.Read | FileShare.Delete,
			BufferSize = 0,
			Options = FileOptions.Asynchronous,
			UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
		});

	[SupportedOSPlatform("windows")]
	private static FileStream CreateWindowsFile(string path)
	{
		using WindowsIdentity identity = WindowsIdentity.GetCurrent();
		FileSecurity security = new();
		security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		security.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl, AccessControlType.Allow));

		return new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.Read | FileShare.Delete, 1, FileOptions.Asynchronous, security);
	}

	[SupportedOSPlatform("windows")]
	private void CreateWindowsFolder()
	{
		using WindowsIdentity identity = WindowsIdentity.GetCurrent();
		DirectorySecurity security = new();
		security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		security.AddAccessRule(new FileSystemAccessRule(
			identity.User!,
			FileSystemRights.FullControl,
			InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
			PropagationFlags.None,
			AccessControlType.Allow));
		new DirectoryInfo(_path).Create(security);
	}
}
