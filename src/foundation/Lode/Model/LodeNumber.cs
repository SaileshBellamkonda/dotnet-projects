// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A decimal number that keeps its digits, trailing zeros included, such as <c>19.90</c>.
/// </summary>
public sealed class LodeNumber : LodeNode
{
	/// <summary>Initializes the value.</summary>
	/// <param name="text">The number as text; it is normalized.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="text"/> is no decimal number.</exception>
	public LodeNumber(string text)
		: base(LodeKind.Number)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The number as text; it is normalized.</value>
	public string Text { get; }
}
