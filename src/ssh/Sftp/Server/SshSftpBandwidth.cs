// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// The bandwidth a server gives its users, as its settings say.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="BytesPerSecondPerSession">The most bytes of one session in one second; <see langword="null"/> for no limit.</param>
/// <param name="BytesPerSecondPerUser">The most bytes of all sessions of one user in one second; <see langword="null"/> for no limit.</param>
/// <param name="BurstBytes">How many bytes can pass at once before a limit delays.</param>
public readonly record struct SshSftpBandwidth(long? BytesPerSecondPerSession, long? BytesPerSecondPerUser, long BurstBytes);
