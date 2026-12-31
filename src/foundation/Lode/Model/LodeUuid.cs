// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A 128-bit identifier.
/// </summary>
public sealed class LodeUuid : LodeNode
{
	/// <summary>Initializes the value.</summary>
	/// <param name="value">The identifier.</param>
	public LodeUuid(Guid value)
		: base(LodeKind.Uuid)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The identifier.</value>
	public Guid Value { get; }
}
