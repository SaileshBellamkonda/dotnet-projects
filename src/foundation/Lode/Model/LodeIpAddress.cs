// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.Lode.Model;

/// <summary>
/// An IPv4 or IPv6 address without zone or prefix length.
/// </summary>
/// <param name="value">The address.</param>
/// <exception cref="ArgumentException">Thrown when <paramref name="value"/> has a zone identifier.</exception>
public sealed class LodeIpAddress(IPAddress value) : LodeNode(LodeKind.IpAddress, Copy(value).GetHashCode())
{
	/// <summary>Gets the content.</summary>
	/// <value>The address.</value>
	public IPAddress Value { get; } = Copy(value);

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> ((LodeIpAddress)other).Value.Equals(Value);

	private static IPAddress Copy(IPAddress value)
	{
		ArgumentNullException.ThrowIfNull(value);
		return value.AddressFamily == AddressFamily.InterNetworkV6 && value.ScopeId != 0
			? throw new ArgumentException("An address with a zone identifier is not a value.", nameof(value))
			: new IPAddress(value.GetAddressBytes());
	}
}
