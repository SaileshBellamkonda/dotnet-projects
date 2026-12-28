// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>Makes the authority of each connection of a server.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal interface ISshServerAuthorityFactory
{
	/// <summary>Makes the authority of one connection.</summary>
	/// <param name="connection">The connection of the server.</param>
	/// <param name="reportedRemoteEndPoint">The client's address, or <see langword="null"/> when there is none.</param>
	/// <param name="unusableKeys">What to do when the host keys that were given cannot be used.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the authority.</returns>
	/// <exception cref="ArgumentException">Thrown when the host keys cannot be used.</exception>
	ValueTask<ISshServerAuthority> CreateAsync(
		SshServerConnection connection,
		EndPoint? reportedRemoteEndPoint,
		Func<ValueTask> unusableKeys,
		CancellationToken cancellationToken = default);
}

/// <summary>Makes authorities that decide in the server's own process.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshInProcessAuthorityFactory : ISshServerAuthorityFactory
{
	/// <inheritdoc />
	public async ValueTask<ISshServerAuthority> CreateAsync(
		SshServerConnection connection,
		EndPoint? reportedRemoteEndPoint,
		Func<ValueTask> unusableKeys,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connection);
		SshInProcessAuthority authority = await SshInProcessAuthority
			.CreateAsync(connection.Settings, reportedRemoteEndPoint, connection.Audit, unusableKeys, cancellationToken)
			.ConfigureAwait(false);
		authority.Serve(connection);

		return authority;
	}
}
