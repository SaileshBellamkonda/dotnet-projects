// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------


namespace GoldBull.Sap.GuiScripting.Testing.Internal;

internal sealed class MockToolbar : SapGuiMockElement
{
	private readonly string[] _buttonIds;

	internal MockToolbar(string id, string[] buttonIds)
		: base(id, SapGuiComponentType.Shell)
	{
		SubType = "Toolbar";
		_buttonIds = [.. buttonIds];
	}

	internal override object? Get(MockElementCall call) => call.Member == "ButtonCount" ? _buttonIds.Length : base.Get(call);

	internal override object? Call(MockElementCall call)
	{
		switch (call.Member)
		{
			case "GetButtonId":
				int position = call.NumberArgument(0);
				return position >= 0 && position < _buttonIds.Length ? _buttonIds[position] : throw call.InvalidArgument("there is no button at this position.");
			case "PressButton":
				call.RoundTrip(SapGuiMockAction.Press(call.FullId, call.TextArgument(0)));
				return null;
			case "SelectMenuItem":
				call.RoundTrip(SapGuiMockAction.Select(call.FullId, call.TextArgument(0)));
				return null;
			default:
				return base.Call(call);
		}
	}
}
