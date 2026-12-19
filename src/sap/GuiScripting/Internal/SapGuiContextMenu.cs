// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// An open context menu, held by a shell control or by the user area of a window.
/// </summary>
internal sealed class SapGuiContextMenu : ISapGuiContextMenu
{
	private readonly SapGuiSession _session;
	private readonly string _ownerId;

	private SapGuiContextMenu(SapGuiSession session, string ownerId, IReadOnlyList<SapGuiContextMenuItem> items)
	{
		_session = session;
		_ownerId = ownerId;
		Items = items;
	}

	/// <inheritdoc />
	public IReadOnlyList<SapGuiContextMenuItem> Items { get; }

	internal static SapGuiContextMenu Read(SapGuiSession session, string ownerId)
	{
		object? menu = session.Dispatcher.GetProperty(Owner(session, ownerId), SapGuiMembers.CURRENT_CONTEXT_MENU);
		if (menu is null)
		{
			return new SapGuiContextMenu(session, ownerId, []);
		}

		try
		{
			return new SapGuiContextMenu(session, ownerId, ReadItems(session.Context.Dispatcher, menu));
		}
		finally
		{
			session.Context.Dispatcher.Release(menu);
		}
	}

	// The window part of an ID, followed by its user area, for example /app/con[0]/ses[0]/wnd[0]/usr.
	internal static string UserAreaOf(string id)
	{
		int window = id.IndexOf("wnd[", StringComparison.Ordinal);
		int end = window < 0 ? -1 : id.IndexOf(']', window);
		return end < 0 ? "wnd[0]/usr" : string.Concat(id.AsSpan(0, end + 1), "/usr");
	}

	/// <inheritdoc />
	public void SelectItem(string functionCode)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(functionCode);
		Invoke(SapGuiMembers.SELECT_CONTEXT_MENU_ITEM, functionCode);
	}

	/// <inheritdoc />
	public void SelectItemByText(string text)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(text);
		Invoke(SapGuiMembers.SELECT_CONTEXT_MENU_ITEM_BY_TEXT, text);
	}

	private static object Owner(SapGuiSession session, string ownerId) => ((SapGuiComponent)session.FindById(ownerId)).ComObject;

	private static List<SapGuiContextMenuItem> ReadItems(IComDispatcher dispatcher, object menu)
	{
		List<object> children;
		try
		{
			children = dispatcher.GetChildren(menu);
		}
		catch (SapGuiException)
		{
			// An entry without a submenu has no children to list.
			return [];
		}

		try
		{
			return
			[
				.. children.Select(child => new SapGuiContextMenuItem(
					dispatcher.GetString(child, SapGuiMembers.NAME),
					dispatcher.GetString(child, SapGuiMembers.TEXT),
					ReadItems(dispatcher, child))),
			];
		}
		finally
		{
			dispatcher.ReleaseAll(children);
		}
	}

	private void Invoke(string member, string argument)
	{
		_session.Dispatcher.Invoke(Owner(_session, _ownerId), member, argument);
		_session.WaitReady();
	}
}
