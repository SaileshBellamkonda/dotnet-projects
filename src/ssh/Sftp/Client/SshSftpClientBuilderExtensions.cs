// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>
/// The verb that adds the SFTP client to a client.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshSftpClientBuilderExtensions
{
	/// <summary>Adds <see cref="ISshSftpClientFactory"/> with the settings given.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="configure">Changes the settings; file transfer stays off unless it is enabled here.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when the scope or the owner is <see langword="null"/>, or the owner is blank.</exception>
	public static ISshChannelsBuilder AddSftpClient(this ISshChannelsBuilder scope, string owner, Action<SshSftpClientOptions>? configure = null) => throw new NotImplementedException();
}
