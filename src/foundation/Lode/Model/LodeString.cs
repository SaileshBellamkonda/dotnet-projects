// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A string.
/// </summary>
public sealed class LodeString : LodeNode
{
	/// <summary>Initializes the value.</summary>
	/// <param name="value">The text.</param>
	public LodeString(string value)
		: base(LodeKind.String)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The text.</value>
	public string Value { get; }
}
