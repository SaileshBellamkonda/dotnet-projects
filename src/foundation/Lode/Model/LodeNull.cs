// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// The value <see langword="null"/>.
/// </summary>
public sealed class LodeNull : LodeNode
{
	/// <summary>Initializes the value.</summary>
	public LodeNull()
		: base(LodeKind.Null, 0)
	{
	}

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> other is LodeNull;
}
