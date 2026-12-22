// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>
/// Opens SFTP clients on connections.
/// </summary>
/// <remarks>
/// <para>
/// Each client runs the <c>sftp</c> subsystem on a session channel of its own.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 2 and 4.
/// </para>
/// </remarks>
public sealed class SshSftpClientFactory : ISshSftpClientFactory
{
	/// <summary>Initializes a new instance of the <see cref="SshSftpClientFactory"/> class.</summary>
	/// <param name="options">The settings, which are copied for each client. File transfer is off by default.</param>
	/// <param name="timeProvider">The clock; <see langword="null"/> uses the system clock.</param>
	public SshSftpClientFactory(SshSftpClientOptions options, TimeProvider? timeProvider = null) => throw new NotImplementedException();

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">Thrown, before anything is sent, when file transfer is not enabled.</exception>
	public ValueTask<ISshSftpClient> OpenAsync(ISshConnection connection, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
