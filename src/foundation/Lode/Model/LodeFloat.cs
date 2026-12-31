// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// An infinity or not-a-number.
/// </summary>
public sealed class LodeFloat : LodeNode
{
	/// <summary>Initializes the value.</summary>
	/// <param name="value">The value.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="value"/> is finite.</exception>
	public LodeFloat(double value)
		: base(LodeKind.Float)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The value.</value>
	public double Value { get; }
}
