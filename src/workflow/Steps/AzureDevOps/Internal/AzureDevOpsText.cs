// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>Bounds a text.</summary>
internal static class AzureDevOpsText
{
	/// <summary>Cuts a text to a length without splitting a surrogate pair.</summary>
	/// <param name="text">The text.</param>
	/// <param name="maxLength">The most UTF-16 characters to keep.</param>
	/// <returns>The text, or its beginning.</returns>
	public static string Cut(string text, int maxLength)
	{
		if (text.Length <= maxLength)
		{
			return text;
		}

		int length = maxLength > 0 && char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
		return text[..length];
	}
}
