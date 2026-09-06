// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// A remote path split into the device file system and the path within it.
/// </summary>
/// <remarks>
/// The result of <see cref="FileTransferCommandSet.Split"/>; <see cref="FileTransferCommandSet.Join"/> builds the full path back from the two parts.
/// </remarks>
/// <param name="FileSystem">The file system prefix such as <c>flash:</c>, an empty string when <paramref name="Path"/> is absolute on the device, or <see langword="null"/> when the path names none.</param>
/// <param name="Path">The path within the file system (or the absolute path when <paramref name="FileSystem"/> is empty).</param>
public readonly record struct RemoteLocation(string? FileSystem, string Path);
