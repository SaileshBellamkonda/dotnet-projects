// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// What a transfer request means, worked out without a connection: the command set of the platform, the remote path split into file system and path, and the confined local path.
/// </summary>
/// <remarks>
/// <para>
/// This is the pre-flight of a transfer. A request that can never succeed fails here, before the credentials are looked up and before a lease or a connection is taken: a request of the
/// wrong shape, a session protocol without a file channel, a platform without file transfer, a remote path the platform refuses, a local path outside the transfer root, a source file that does not
/// exist, a destination directory that does not exist. The plan holds no device state and is not changed by running the transfer.
/// </para>
/// <para>
/// The remote path is split by the command set (<c>flash:/image.bin</c> is the file system <c>flash:</c> and the path <c>image.bin</c>; an absolute Linux path has the empty file system). A request
/// that names a file system itself is combined with the path under the rule of the original request: a path that already starts with that file system is cut to the part behind it, any other text is
/// the path within the file system. A file system that is still <see langword="null"/> is the default of the command set, or is detected on the device when the command set has none.
/// </para>
/// </remarks>
internal sealed class FileTransferPlan
{
	private const string NO_FILE_CHANNEL_MESSAGE = "File transfer is not supported over the session protocol of this credential domain, which has no file channel. Select a protocol that carries one with the matching Use...Protocol verb.";

	private FileTransferPlan(
		FileTransferRequest request,
		FileTransferCommandSet commandSet,
		string deviceType,
		string? fileSystem,
		string path,
		string? localSource,
		LocalFileTarget? localTarget,
		bool needsOwnConnection)
	{
		Request = request;
		CommandSet = commandSet;
		DeviceType = deviceType;
		FileSystem = fileSystem;
		Path = path;
		LocalSource = localSource;
		LocalTarget = localTarget;
		NeedsOwnConnection = needsOwnConnection;
	}

	/// <summary>Gets the request the plan was made for.</summary>
	/// <value>The request.</value>
	internal FileTransferRequest Request { get; }

	/// <summary>Gets the command set of the platform.</summary>
	/// <value>The command set the registry holds under the name the descriptor gives.</value>
	internal FileTransferCommandSet CommandSet { get; }

	/// <summary>Gets the device type of the transfer.</summary>
	/// <value>The registered device type, as resolved from the target.</value>
	internal string DeviceType { get; }

	/// <summary>Gets the file system of the remote file.</summary>
	/// <value>A file system such as <c>flash:</c>; the empty string for an absolute path; <see langword="null"/> when the default of the command set or the device decides.</value>
	internal string? FileSystem { get; }

	/// <summary>Gets the remote path within <see cref="FileSystem"/>.</summary>
	/// <value>A path the command set has validated.</value>
	internal string Path { get; }

	/// <summary>Gets the canonical local file an upload reads.</summary>
	/// <value>An existing file inside the transfer root, or <see langword="null"/> when the upload sends <see cref="FileTransferRequest.Content"/> or the transfer is a download.</value>
	internal string? LocalSource { get; }

	/// <summary>Gets the confined local destination of a download.</summary>
	/// <value>The canonical path below the transfer root and whether a file is already there, or <see langword="null"/> for an upload.</value>
	internal LocalFileTarget? LocalTarget { get; }

	/// <summary>Gets whether the file channel needs a connection of its own.</summary>
	/// <value><see langword="true"/> when the platform does not accept further channels on the connection that carries its shell (<see cref="PlatformDescriptor.SupportsMultipleChannels"/> is <see langword="false"/>).</value>
	internal bool NeedsOwnConnection { get; }

	/// <summary>Checks the shape of a request: the direction is defined and the sources match it.</summary>
	/// <param name="request">The request.</param>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The remote path is blank, the direction is not defined, an upload does not name exactly one of the local path and the content, or a download does not name a local path and no content.</exception>
	internal static void ValidateShape(FileTransferRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.RemotePath, nameof(request));

		if (!Enum.IsDefined(request.Direction))
		{
			throw new ArgumentException("The transfer direction is not valid.", nameof(request));
		}

		bool hasContent = request.Content.HasValue;
		bool hasLocalPath = request.LocalPath is not null;
		if (request.Direction == FileTransferDirection.Put && hasContent == hasLocalPath)
		{
			throw new ArgumentException("An upload needs exactly one of LocalPath and Content.", nameof(request));
		}

		if (request.Direction == FileTransferDirection.Get && (hasContent || !hasLocalPath))
		{
			throw new ArgumentException("A download needs LocalPath and no Content.", nameof(request));
		}
	}

	/// <summary>Works out what a request means for a device.</summary>
	/// <param name="request">The request.</param>
	/// <param name="device">The device the call was resolved to.</param>
	/// <param name="descriptor">The descriptor of the platform of the device.</param>
	/// <param name="registry">The registry that holds the command sets; the one that answers to <see cref="PlatformDescriptor.FileTransferPlatform"/> is used.</param>
	/// <param name="fileTransferRoot">The root every local path is confined to (<see cref="NetTillerOptions.FileTransferRoot"/>), or <see langword="null"/> when local paths are not allowed.</param>
	/// <returns>The plan.</returns>
	/// <exception cref="ArgumentException">The request has the wrong shape (see <see cref="ValidateShape"/>).</exception>
	/// <exception cref="DeviceUnsupportedException">The descriptor of the session protocol of the device says that it has no file channel, or the registry holds no command set under the name of its platform; the messages are fixed.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="device"/>, <paramref name="descriptor"/>, or <paramref name="registry"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceFileTransferException">The remote path or the file system is not allowed by the command set, or the local path is not allowed (no transfer root, outside it, a directory, a source that does not exist, a destination whose directory does not exist).</exception>
	internal static FileTransferPlan Create(FileTransferRequest request, ResolvedDevice device, PlatformDescriptor descriptor, DeviceDriverRegistry registry, string? fileTransferRoot)
	{
		ValidateShape(request);
		ArgumentNullException.ThrowIfNull(device);
		ArgumentNullException.ThrowIfNull(descriptor);
		ArgumentNullException.ThrowIfNull(registry);

		// A file transfer needs a file channel next to the shell, and a protocol that has none says so in its descriptor: the refusal does not depend on whether the transport would allow a shell session. Whether the connection of
		// a protocol that does not say so carries one is known only when it is open: the capability providers decide then (FileTransferProviders), and the transfer ends with the refusal that the connection offers no file
		// channel when none serves it.
		if (device.Transport is { SupportsFileChannel: false })
		{
			throw new DeviceUnsupportedException(NO_FILE_CHANNEL_MESSAGE);
		}

		if (!registry.TryGetFileTransferCommandSet(descriptor.FileTransferPlatform, out FileTransferCommandSet? commandSet))
		{
			throw new DeviceUnsupportedException($"File transfer is not supported for device type '{device.DeviceType}'.");
		}

		return ForCommandSet(request, device, commandSet, !descriptor.SupportsMultipleChannels, fileTransferRoot);
	}

	/// <summary>Works out what a request means for a device whose command set is already known.</summary>
	/// <param name="request">The request.</param>
	/// <param name="device">The device the call was resolved to.</param>
	/// <param name="commandSet">The command set of the device.</param>
	/// <param name="needsOwnConnection">Whether the file channel needs a connection of its own.</param>
	/// <param name="fileTransferRoot">The root every local path is confined to, or <see langword="null"/> when local paths are not allowed.</param>
	/// <returns>The plan.</returns>
	/// <exception cref="ArgumentException">The request has the wrong shape (see <see cref="ValidateShape"/>).</exception>
	/// <exception cref="DeviceFileTransferException">The remote path, the file system or the local path is not allowed.</exception>
	/// <remarks>
	/// <para>This is the part of <see cref="Create"/> behind the lookup of the command set. A caller that holds a command set (a test that wraps one to probe the cleanup) uses it directly.</para>
	/// </remarks>
	internal static FileTransferPlan ForCommandSet(FileTransferRequest request, ResolvedDevice device, FileTransferCommandSet commandSet, bool needsOwnConnection, string? fileTransferRoot)
	{
		ValidateShape(request);
		ArgumentNullException.ThrowIfNull(device);
		ArgumentNullException.ThrowIfNull(commandSet);

		(string? fileSystem, string path) = ResolveRemote(commandSet, request);

		string? localSource = null;
		LocalFileTarget? localTarget = null;
		if (request.Direction == FileTransferDirection.Get)
		{
			localTarget = LocalPathGuard.ResolveDestinationFile(fileTransferRoot, request.LocalPath!);
		}
		else if (request.LocalPath is not null)
		{
			localSource = LocalPathGuard.ResolveSourceFile(fileTransferRoot, request.LocalPath);
		}

		// The path is checked in the form it will reach the shell and the file channel as soon as the file system is known; when the device has to name it, the service checks the full path after that.
		if (fileSystem is not null || commandSet.DefaultFileSystem is not null)
		{
			ValidateFullPath(commandSet, fileSystem ?? commandSet.DefaultFileSystem!, path);
		}

		return new FileTransferPlan(request, commandSet, device.DeviceType, fileSystem, path, localSource, localTarget, needsOwnConnection);
	}

	/// <summary>Builds the full remote path of a file on a file system and checks it.</summary>
	/// <param name="commandSet">The command set.</param>
	/// <param name="fileSystem">The file system, the empty string for an absolute path.</param>
	/// <param name="path">The path within the file system, or an absolute path.</param>
	/// <returns>The full remote path, as used in the commands and in the file channel.</returns>
	/// <exception cref="DeviceFileTransferException">The command set does not allow the path or the file system.</exception>
	internal static string ValidateFullPath(FileTransferCommandSet commandSet, string fileSystem, string path)
	{
		ArgumentNullException.ThrowIfNull(commandSet);
		ArgumentNullException.ThrowIfNull(fileSystem);
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		if (fileSystem.Length > 0)
		{
			commandSet.ValidateFileSystem(fileSystem);
		}

		commandSet.ValidateRemotePath(path);
		string full = commandSet.Join(fileSystem, path);
		commandSet.ValidateRemotePath(full);
		commandSet.ValidateChannelPath(full);
		return full;
	}

	private static (string? FileSystem, string Path) ResolveRemote(FileTransferCommandSet commandSet, FileTransferRequest request)
	{
		commandSet.ValidateRemotePath(request.RemotePath);
		if (request.FileSystem is not null)
		{
			commandSet.ValidateFileSystem(request.FileSystem);
		}

		RemoteLocation location = commandSet.Split(request.RemotePath);
		if (request.FileSystem is null)
		{
			return (location.FileSystem, location.Path);
		}

		// The path already carries the same file system: strip it; otherwise the whole text is the path within the given file system.
		bool sameFileSystem = location.FileSystem is { Length: > 0 }
			&& string.Equals(location.FileSystem.TrimEnd('/'), request.FileSystem.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
		return (request.FileSystem, sameFileSystem ? location.Path : request.RemotePath);
	}
}
