// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The verbs of forwarding.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 7.
/// </para>
/// </remarks>
public static class SshForwardingBuilderExtensions
{
	/// <summary>Adds a forwarding protocol by the connector that reaches its targets.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="connector">The connector; the key is its protocol name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshForwardingBuilder AddForwardingConnector(this ISshForwardingBuilder scope, string owner, ISshForwardingConnector connector) => throw new NotImplementedException();

	/// <summary>Removes a forwarding protocol.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="protocolName">The name of the protocol.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshForwardingBuilder RemoveForwardingConnector(this ISshForwardingBuilder scope, string owner, string protocolName) => throw new NotImplementedException();
}
