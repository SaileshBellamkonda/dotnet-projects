// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>Writes text of workflow input into a field that Azure DevOps reads as HTML.</summary>
internal static class AzureDevOpsHtml
{
	/// <summary>Encodes a plain text, so that it adds no markup and no mention that is written as markup.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The HTML that shows the text, with a <c>&lt;br&gt;</c> for each line break.</returns>
	// The breaks come after the encoding, which would otherwise encode them too.
	public static string Encode(string text) => WebUtility.HtmlEncode(text).ReplaceLineEndings("<br>");
}
