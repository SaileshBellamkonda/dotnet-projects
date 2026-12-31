// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// The value <c>true</c> or <c>false</c>.
/// </summary>
public sealed class LodeBoolean : LodeNode
{
	/// <summary>Initializes the value.</summary>
	/// <param name="value">The truth value.</param>
	public LodeBoolean(bool value)
		: base(LodeKind.Boolean)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The truth value.</value>
	public bool Value { get; }
}
