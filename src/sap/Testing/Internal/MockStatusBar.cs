// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// The <c>GuiStatusbar</c> of a session.
/// </summary>
internal sealed class MockStatusBar(MockSession session) : MockComObject
{
	internal override object? Get(string member, object?[] args) => member switch
	{
		"Id" => $"{session.Id}/wnd[0]/sbar",
		"Name" => "sbar",
		"Type" => "GuiStatusbar",
		"TypeAsNumber" => (int)SapGuiComponentType.Statusbar,
		"Text" => session.Status.Text,
		"MessageType" => session.Status.Type switch
		{
			SapGuiMessageType.Success => "S",
			SapGuiMessageType.Warning => "W",
			SapGuiMessageType.Error => "E",
			SapGuiMessageType.Information => "I",
			SapGuiMessageType.Abort => "A",
			_ => string.Empty,
		},
		"MessageId" => session.Status.MessageId,
		"MessageNumber" => session.Status.MessageNumber,
		"MessageParameter" => string.Empty,
		"MessageAsPopup" => false,
		"ContainerType" => false,
		_ => base.Get(member, args),
	};
}
