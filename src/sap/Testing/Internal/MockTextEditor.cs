// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// A text editor control; its lines are those of its text.
/// </summary>
internal sealed class MockTextEditor : SapGuiMockElement
{
	internal MockTextEditor(string id)
		: base(id, SapGuiComponentType.Shell)
	{
		SubType = "TextEdit";
	}

	private string[] Lines => Text.Length == 0 ? [] : Text.Split('\n');

	internal override object? Get(MockElementCall call) => call.Member == "LineCount" ? Lines.Length : base.Get(call);

	internal override object? Call(MockElementCall call)
	{
		switch (call.Member)
		{
			case "GetLineText":
				int line = call.NumberArgument(0);
				return line >= 0 && line < Lines.Length ? Lines[line].TrimEnd('\r') : throw call.InvalidArgument($"the editor has {Lines.Length} lines.");
			case "SetSelectionIndexes":
				return null;
			default:
				return base.Call(call);
		}
	}
}
