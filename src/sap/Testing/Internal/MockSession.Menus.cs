// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

// Context menus and value helps: what stays open between two calls of the library.
internal sealed partial class MockSession
{
	private (SapGuiMockElement Element, SapGuiMockScreen Screen, string FullId)? _focus;
	private (SapGuiMockElement Owner, string FullId)? _menu;
	private (SapGuiMockScreen Popup, SapGuiMockElement Field, string FieldId)? _valueHelp;

	internal void Focus(SapGuiMockElement element, SapGuiMockScreen screen, string fullId) => _focus = (element, screen, fullId);

	internal void OpenMenu(SapGuiMockElement owner, string fullId) => _menu = (owner, fullId);

	// A shell holds its own menu; the menu of any other control belongs to the user area of its window.
	internal bool HoldsMenu(SapGuiMockElement holder, string holderId) =>
		_menu is { } menu && (menu.Owner.Type == SapGuiComponentType.Shell
			? menu.Owner == holder
			: string.Equals(holderId, $"{menu.FullId[..(menu.FullId.IndexOf(']', StringComparison.Ordinal) + 1)]}/usr", StringComparison.Ordinal));

	internal MockMenu? CurrentMenu(SapGuiMockElement holder, string holderId) =>
		HoldsMenu(holder, holderId) ? new MockMenu(item: null, _menu!.Value.Owner.ContextMenu) : null;

	internal void SelectMenuItem(SapGuiMockScreen screen, string member, string argument)
	{
		(SapGuiMockElement owner, string fullId) = _menu!.Value;
		bool byText = member == "SelectContextMenuItemByText";
		SapGuiContextMenuItem item = owner.ContextMenu.Find(candidate => string.Equals(byText ? candidate.Text : candidate.FunctionCode, argument, StringComparison.Ordinal))
			?? throw new SapGuiException($"The context menu of '{fullId}' has no entry '{argument}'.") { MemberName = member };

		Perform(SapGuiMockAction.Select(fullId, item.FunctionCode), screen);
	}

	private void CloseMenu() => _menu = null;

	private bool HandleValueHelpKey(SapGuiMockScreen screen, SapGuiVKey key)
	{
		if (_valueHelp is { } open && open.Popup == screen)
		{
			Record(SapGuiMockAction.Key(key));
			Choose(open, key);
			return true;
		}

		if (key != SapGuiVKey.F4 || _focus is not { } focus || focus.Screen != screen || focus.Element.HitList is not { } hits)
		{
			return false;
		}

		SapGuiMockAction action = SapGuiMockAction.Key(key);
		if ((screen.FindSetup(action) ?? Mock.FindSetup(action)) is not null)
		{
			// The test says itself what F4 does here.
			return false;
		}

		Record(action);
		Status = MockStatus.None;
		hits.ResetSelection();

		SapGuiMockScreen popup = new("Value help", isPopup: true) { Program = "SAPLSDH4", ScreenNumber = 200 };
		popup.Attach(hits);
		_valueHelp = (popup, focus.Element, focus.FullId);
		Show(popup);
		return true;
	}

	private void Choose((SapGuiMockScreen Popup, SapGuiMockElement Field, string FieldId) open, SapGuiVKey key)
	{
		SapGuiMockGrid hits = open.Field.HitList!;
		int row = hits.SelectedRows.Count > 0 ? hits.SelectedRows[0] : hits.CurrentRow;
		if (key == SapGuiVKey.Enter && row >= 0)
		{
			open.Field.Text = hits.Cell(row, hits.FirstColumn);
			Record(SapGuiMockAction.Input(open.FieldId, open.Field.Text));
		}
		else if (key != SapGuiVKey.F12)
		{
			return;
		}

		_valueHelp = null;
		ClosePopup(open.Popup);
	}
}
