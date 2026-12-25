// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// Holds transfers back so that they keep to the bandwidth of a server.
/// </summary>
/// <remarks>
/// <para>
/// One limiter serves every session of a server, so that what the sessions of a user transfer adds up. The built-in one
/// is <see cref="SshSftpBandwidthLimiter"/>.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshSftpBandwidthLimiter
{
	/// <summary>Starts limiting a session.</summary>
	/// <param name="userName">The user of the session.</param>
	/// <param name="bandwidth">The bandwidth the settings of the server give.</param>
	/// <returns>What the session waits on, which it disposes of when it ends.</returns>
	ISshSftpBandwidthSession Open(string userName, SshSftpBandwidth bandwidth);
}
