// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// One line of a configuration and the lines of the block that it opens.
/// </summary>
/// <param name="lineNumber">The number of the line in the text, from 1.</param>
/// <param name="text">The line without its indentation and trailing white space, otherwise as printed.</param>
/// <param name="isText">Whether the line is text of a banner or of a quoted value.</param>
internal sealed class ConfigBlockNode(int lineNumber, string text, bool isText = false)
{
	/// <summary>Gets whether the line is text of a banner or of a quoted value, and so no line of the configuration.</summary>
	public bool IsText { get; } = isText;

	/// <summary>Gets the number of the line in the text, from 1.</summary>
	public int LineNumber { get; } = lineNumber;

	/// <summary>Gets the line without its indentation and trailing white space.</summary>
	public string Text { get; } = text;

	/// <summary>Gets the lines directly below this one, in the order of the text.</summary>
	public List<ConfigBlockNode> Children { get; } = [];
}
