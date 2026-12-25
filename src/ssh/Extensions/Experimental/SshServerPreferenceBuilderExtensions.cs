// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Extensions.Experimental.ServerAlgorithms;
using GoldBull.Ssh.Protocol.Features;

namespace GoldBull.Ssh.Extensions.Experimental;

/// <summary>
/// Turns server algorithm preference on: the server's order decides the algorithms. Referencing the package adds
/// nothing on its own.
/// </summary>
/// <remarks>
/// <para>
/// A client sends <c>server-algs-c</c> and a server <c>server-algs-s</c> among its key exchange names. The order changes
/// only when both arrive in the same round, and no algorithm is offered that was not offered before.
/// </para>
/// <para>
/// Specification: draft-bider-ssh-server-algs-00 sections 3, 4 and 6.
/// </para>
/// </remarks>
public static class SshServerPreferenceBuilderExtensions
{
	/// <summary>Sends the indicator of this side.</summary>
	/// <typeparam name="TBuilder">A client or a server builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The assembly or package that turns it on.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the owner is blank.</exception>
	public static TBuilder UseServerAlgorithmPreference<TBuilder>(this TBuilder builder, string owner)
		where TBuilder : ISshBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		return builder.ConfigureTransport(transport => transport.AddExtension(owner, new SshServerAlgorithmPreference()));
	}
}
