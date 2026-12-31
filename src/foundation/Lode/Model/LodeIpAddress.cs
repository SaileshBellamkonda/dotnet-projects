// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// An IPv4 or IPv6 address without zone or prefix length.
/// </summary>
public sealed class LodeIpAddress : LodeNode
{
	/// <summary>Initializes the value.</summary>
	/// <param name="value">The address.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="value"/> has a zone identifier.</exception>
	public LodeIpAddress(IPAddress value)
		: base(LodeKind.IpAddress)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The address.</value>
	public IPAddress Value { get; }
}
