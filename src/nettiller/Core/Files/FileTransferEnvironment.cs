// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// The ambient services of a transfer, injectable so that tests need no real clock, disk, or device.
/// </summary>
internal sealed class FileTransferEnvironment
{
	/// <summary>Gets the environment used by production code.</summary>
	/// <value>A shared instance: the system clock, the real free-space query, and the default time limit.</value>
	internal static FileTransferEnvironment Default { get; } = new();

	/// <summary>Gets the clock that measures the transfer duration.</summary>
	/// <value>The time provider.</value>
	internal TimeProvider Time { get; init; } = TimeProvider.System;

	/// <summary>Gets the overall time limit of one transfer.</summary>
	/// <value>A positive time span. Defaults to <see cref="NetTillerOptions.FileTransferTimeout"/>'s default of 30 minutes; the client passes the configured value.</value>
	internal TimeSpan TransferTimeout { get; init; } = NetTillerOptions.DefaultFileTransferTimeout;

	/// <summary>Gets the longest time from the start of the exchange with the device to its first answer, for a provider that bounds it (<see cref="IStartBoundedFileTransferProvider"/>).</summary>
	/// <value>A positive time span. Defaults to <see cref="NetTillerOptions.FileTransferStartTimeout"/>'s default of 30 seconds; the client passes the configured value.</value>
	/// <remarks>The limit is separate from <see cref="TransferTimeout"/> so that a device that never starts the transfer fails in seconds, not after the limit of the whole transfer.</remarks>
	internal TimeSpan StartTimeout { get; init; } = NetTillerOptions.DefaultFileTransferStartTimeout;

	/// <summary>Gets the time limit of the cleanup that follows a failed upload (deleting the partial or unverified file on the device).</summary>
	/// <value>A time span. Defaults to <see cref="NetTillerOptions.FileTransferCleanupTimeout"/>. The cleanup has a limit of its own because the token of the transfer is already cancelled or expired when a copy fails that way.</value>
	internal TimeSpan CleanupTimeout { get; init; } = NetTillerOptions.FileTransferCleanupTimeout;

	/// <summary>Gets the source of the unique token in the temporary name of a staged upload.</summary>
	/// <value>A function that returns a token made of letters and digits; a new GUID by default. Tests substitute a fixed value.</value>
	internal Func<string> NewStagingToken { get; init; } = static () => Guid.NewGuid().ToString("N");

	/// <summary>Gets the logger of the notes a transfer leaves about a step that did not fail it (the permissions of a replaced file that could not be copied).</summary>
	/// <value>The logger, or <see langword="null"/> for none (nothing is logged). The messages carry the platform name and a bounded outcome, never a path, a command, or device output.</value>
	internal ILogger? Logger { get; init; }

	/// <summary>Gets the query for the free space of the local volume that holds a directory.</summary>
	/// <value>A function that returns the free bytes, or <see langword="null"/> when the space cannot be determined (the check is then skipped).</value>
	internal Func<string, long?> LocalFreeSpace { get; init; } = QueryLocalFreeSpace;

	private static long? QueryLocalFreeSpace(string directory)
	{
		try
		{
			string? name = OperatingSystem.IsWindows() ? Path.GetPathRoot(directory) : directory;
			return name is null ? null : new DriveInfo(name).AvailableFreeSpace;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			_ = ex;
			return null;
		}
	}
}
