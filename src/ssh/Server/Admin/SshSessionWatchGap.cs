// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// Output of a watched session that the watcher did not get, because it read too slowly.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="Position">The number of bytes read from the watch before the loss.</param>
/// <param name="Length">The number of bytes lost there.</param>
public readonly record struct SshSessionWatchGap(long Position, long Length);
