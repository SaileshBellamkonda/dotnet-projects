// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The rule of a one-line text of an operation: what a policy, a gate and an audit trail read.
/// </summary>
internal static class OperationText
{
	internal const int MAX_LENGTH = 2048;

	internal static bool IsLine([NotNullWhen(true)] string? text)
	{
		if (string.IsNullOrWhiteSpace(text) || text.Length > MAX_LENGTH)
		{
			return false;
		}

		foreach (char character in text)
		{
			// The line and paragraph separators break a line without being control characters.
			if (char.IsControl(character) || character is (char)0x2028 or (char)0x2029)
			{
				return false;
			}
		}

		return true;
	}
}
