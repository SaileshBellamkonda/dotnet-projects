// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

namespace GoldBull.Lode.Model;

/// <summary>
/// A whole number of any size.
/// </summary>
public sealed class LodeInteger : LodeNode
{
	/// <summary>Initializes the value.</summary>
	/// <param name="value">The number.</param>
	public LodeInteger(BigInteger value)
		: base(LodeKind.Integer)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The number.</value>
	public BigInteger Value { get; }
}
