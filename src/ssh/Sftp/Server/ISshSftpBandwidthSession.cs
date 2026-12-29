// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// The bandwidth of one session.
/// </summary>
/// <remarks>
/// <para>
/// A session asks before it replies to what carried data: the bytes a read returns, the bytes a write brought, and those
/// of an added extension's request and reply. A copy within the server carries none.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshSftpBandwidthSession : IDisposable
{
	/// <summary>Waits until a number of bytes may have been transferred. It delays and never refuses.</summary>
	/// <param name="bytes">The number of bytes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the bytes fit the bandwidth.</returns>
	ValueTask WaitAsync(long bytes, CancellationToken cancellationToken = default);
}
