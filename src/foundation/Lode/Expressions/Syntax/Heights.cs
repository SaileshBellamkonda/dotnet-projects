// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// The nesting of the evaluations that a part needs.
/// </summary>
internal static class Heights
{
	/// <summary>Gets one more than the highest nesting of the operands.</summary>
	/// <param name="operands">The operands; a value or <see langword="null"/> needs no evaluation.</param>
	/// <returns>The nesting of a part with these operands.</returns>
	public static int Above(params ReadOnlySpan<LodeNode?> operands)
	{
		int highest = 0;
		foreach (LodeNode? operand in operands)
		{
			if (operand is LodeDeferred part)
			{
				highest = Math.Max(highest, part.Height);
			}
		}

		return highest + 1;
	}

	/// <summary>Gets one more than the highest nesting of the operands.</summary>
	/// <param name="operands">The operands.</param>
	/// <returns>The nesting of a part with these operands.</returns>
	public static int Above(IReadOnlyList<LodeNode> operands)
	{
		int highest = 0;
		foreach (LodeNode operand in operands)
		{
			if (operand is LodeDeferred part)
			{
				highest = Math.Max(highest, part.Height);
			}
		}

		return highest + 1;
	}
}
