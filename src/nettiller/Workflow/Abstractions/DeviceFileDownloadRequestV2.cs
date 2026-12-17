// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Represents a request to download a file from a network device to the worker's file system.
/// </summary>
/// <param name="RemotePath">The source path on the device.</param>
/// <param name="LocalPath">The destination path on the worker's file system, relative to the worker's configured transfer root.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// Downloads always stream to <see cref="LocalPath"/>; file content is never returned inline, keeping it out of the the workflow engine
/// workflow history.
/// </remarks>
/// <seealso cref="DeviceFileTransferResultV2"/>
public sealed record DeviceFileDownloadRequestV2(string RemotePath, string LocalPath, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets or sets the device file system to use, for example <c>flash:</c>.
	/// </summary>
	/// <value>A file system name, or <see langword="null"/> to auto-detect.</value>
	public string? FileSystem { get; init; }

	/// <summary>
	/// Gets or sets whether an existing local file may be replaced.
	/// </summary>
	/// <value><see langword="true"/> to replace an existing file. Defaults to <see langword="false"/>.</value>
	public bool Overwrite { get; init; }

	/// <summary>
	/// Gets or sets whether the transferred file's hash is verified.
	/// </summary>
	/// <value><see langword="true"/> to verify. Defaults to <see langword="true"/>.</value>
	public bool VerifyHash { get; init; } = true;
}
