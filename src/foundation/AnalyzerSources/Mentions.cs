// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AnalyzerSources;

/// <summary>
/// Tells a mention of a member from a use of it.
/// </summary>
internal static class Mentions
{
	/// <summary>
	/// Says whether an operation only names a member, as <c>nameof</c> does.
	/// </summary>
	/// <param name="operation">The operation.</param>
	/// <returns><see langword="true"/> when the operation is inside <c>nameof</c>.</returns>
	public static bool IsOnlyNamed(IOperation operation)
	{
		for (IOperation? current = operation.Parent; current is not null; current = current.Parent)
		{
			if (current.Kind == OperationKind.NameOf)
			{
				return true;
			}
		}

		return false;
	}
}
