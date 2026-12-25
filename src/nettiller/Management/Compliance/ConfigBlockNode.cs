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
/// <param name="isIgnored">Whether the line is no line of the configuration.</param>
internal sealed class ConfigBlockNode(int lineNumber, string text, bool isIgnored = false)
{
	/// <summary>Gets or sets whether the line, with the lines below it, is no configuration: the text of a banner or a macro, or what the device does not run.</summary>
	public bool IsIgnored { get; set; } = isIgnored;

	/// <summary>Gets or sets whether the line is a comment. The lines indented below it are configuration like any other.</summary>
	public bool IsComment { get; set; }

	/// <summary>Gets or sets whether a masked path may have deactivated the line, so that it can fail a check and not pass one.</summary>
	public bool MayBeInactive { get; set; }

	/// <summary>Gets the number of the line in the text, from 1.</summary>
	public int LineNumber { get; } = lineNumber;

	/// <summary>Gets the line without its indentation and trailing white space.</summary>
	public string Text { get; } = text;

	/// <summary>Gets the lines directly below this one, in the order of the text.</summary>
	public List<ConfigBlockNode> Children { get; } = [];
}
