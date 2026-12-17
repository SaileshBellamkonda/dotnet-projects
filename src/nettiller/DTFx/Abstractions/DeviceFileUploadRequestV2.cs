// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents a request to upload a file to a network device.
/// </summary>
/// <param name="RemotePath">The destination path on the device.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// <para>
/// The primary path streams from <see cref="LocalPath"/>, a path on the worker's file system relative to the worker's
/// configured transfer root, keeping file content out of the DTFx orchestration history. An inline, hard-capped base64
/// escape hatch (<see cref="InlineContentBase64"/>) is available for small payloads. Exactly one of the two must be set.
/// </para>
/// </remarks>
/// <seealso cref="DeviceFileTransferResultV2"/>
public sealed record DeviceFileUploadRequestV2(string RemotePath, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets or sets the source path on the worker's file system, relative to the worker's configured transfer root.
	/// </summary>
	/// <value>A path, or <see langword="null"/> when <see cref="InlineContentBase64"/> is used.</value>
	public string? LocalPath { get; init; }

	/// <summary>
	/// Gets or sets the file content, base64 encoded, for small payloads.
	/// </summary>
	/// <value>Base64 text, or <see langword="null"/> when <see cref="LocalPath"/> is used. Its decoded size is capped by the worker's configuration.</value>
	public string? InlineContentBase64 { get; init; }

	/// <summary>
	/// Gets or sets the device file system to use, for example <c>flash:</c>.
	/// </summary>
	/// <value>A file system name, or <see langword="null"/> to auto-detect.</value>
	public string? FileSystem { get; init; }

	/// <summary>
	/// Gets or sets whether an existing destination file may be replaced.
	/// </summary>
	/// <value><see langword="true"/> to replace an existing file. Defaults to <see langword="false"/>.</value>
	public bool Overwrite { get; init; }

	/// <summary>
	/// Gets or sets whether the transferred file's hash is verified on the device.
	/// </summary>
	/// <value><see langword="true"/> to verify. Defaults to <see langword="true"/>.</value>
	public bool VerifyHash { get; init; } = true;
}
