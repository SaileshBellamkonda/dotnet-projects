// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// The main window, or a popup on top of it.
/// </summary>
internal sealed class MockWindow(MockSession session, SapGuiMockScreen screen, int index) : MockComObject
{
	// A transparent 1 x 1 PNG image.
	private const string IMAGE = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

	private bool _iconic;

	private string Name => string.Create(CultureInfo.InvariantCulture, $"wnd[{index}]");

	internal override object? Get(string member, object?[] args) => member switch
	{
		"Id" => $"{session.Id}/{Name}",
		"Name" => Name,
		"Type" => screen.IsPopup ? "GuiModalWindow" : "GuiMainWindow",
		"TypeAsNumber" => (int)(screen.IsPopup ? SapGuiComponentType.ModalWindow : SapGuiComponentType.MainWindow),
		"Text" => screen.Title,
		"PopupDialogText" when screen.IsPopup => screen.Message,
		"Changeable" => true,
		"ContainerType" => true,
		"Iconic" => _iconic,
		"Children" => new MockCollection([.. screen.ChildrenOf(string.Empty).Select(element => new MockNode(session, screen, index, element))]),
		_ => base.Get(member, args),
	};

	internal override object? Call(string member, object?[] args)
	{
		switch (member)
		{
			case "FindById":
				return session.Resolve($"{Name}/{Text(args[0])}");
			case "IsVKeyAllowed":
				return screen.Allows((SapGuiVKey)Number(args[0]));
			case "SendVKey":
				session.SendKey(screen, (SapGuiVKey)Number(args[0]));
				return null;
			case "Close":
				if (!session.ClosePopup(screen))
				{
					session.Connection.CloseSession(session);
				}

				return null;
			case "Iconify":
				_iconic = true;
				return null;
			case "Restore":
				_iconic = false;
				return null;
			case "Maximize" or "SetFocus" or "Visualize":
				return null;
			case "HardCopyToMemory":
				return Convert.FromBase64String(IMAGE);
			default:
				return base.Call(member, args);
		}
	}
}
