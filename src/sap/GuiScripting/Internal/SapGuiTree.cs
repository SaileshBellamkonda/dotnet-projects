// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiTree"/>.
/// </summary>
internal sealed class SapGuiTree : SapGuiComponent, ISapGuiTree
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiTree"/> class.
	/// </summary>
	/// <param name="session">The session that tracks the COM object.</param>
	/// <param name="comObject">The component COM object.</param>
	/// <param name="componentType">The component type that SAP GUI reported.</param>
	internal SapGuiTree(SapGuiSession session, object comObject, SapGuiComponentType componentType)
		: base(session, comObject, componentType)
	{
	}

	private protected override string ContextMenuMember => SapGuiMembers.DEFAULT_CONTEXT_MENU;

	/// <inheritdoc />
	public ISapGuiContextMenu ShowNodeContextMenu(string nodeKey)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeKey);
		return ShowMenu(SapGuiMembers.NODE_CONTEXT_MENU, nodeKey);
	}

	/// <inheritdoc />
	public ISapGuiContextMenu ShowItemContextMenu(string nodeKey, string itemName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeKey);
		ArgumentException.ThrowIfNullOrWhiteSpace(itemName);
		return ShowMenu(SapGuiMembers.ITEM_CONTEXT_MENU, nodeKey, itemName);
	}

	/// <inheritdoc />
	public string SelectedNode => Dispatcher.GetString(ComObject, SapGuiMembers.SELECTED_NODE);

	/// <inheritdoc />
	public IReadOnlyList<string> GetAllNodeKeys() => Dispatcher.ReadStrings(Dispatcher.Invoke(ComObject, SapGuiMembers.GET_ALL_NODE_KEYS));

	/// <inheritdoc />
	public string GetNodeText(string nodeKey)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeKey);

		return Convert.ToString(Dispatcher.Invoke(ComObject, SapGuiMembers.GET_NODE_TEXT_BY_KEY, nodeKey), CultureInfo.InvariantCulture) ?? string.Empty;
	}

	/// <inheritdoc />
	public string GetItemText(string nodeKey, string itemName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeKey);
		ArgumentException.ThrowIfNullOrWhiteSpace(itemName);

		return Convert.ToString(Dispatcher.Invoke(ComObject, SapGuiMembers.GET_ITEM_TEXT, nodeKey, itemName), CultureInfo.InvariantCulture) ?? string.Empty;
	}

	/// <inheritdoc />
	public string FindNodeKeyByPath(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		return Convert.ToString(Dispatcher.Invoke(ComObject, SapGuiMembers.FIND_NODE_KEY_BY_PATH, path), CultureInfo.InvariantCulture) ?? string.Empty;
	}

	/// <inheritdoc />
	public void ExpandNode(string nodeKey) => InvokeNodeAction(SapGuiMembers.EXPAND_NODE, nodeKey);

	/// <inheritdoc />
	public void CollapseNode(string nodeKey) => InvokeNodeAction(SapGuiMembers.COLLAPSE_NODE, nodeKey);

	/// <inheritdoc />
	public void SelectNode(string nodeKey) => InvokeNodeAction(SapGuiMembers.SELECT_NODE, nodeKey);

	/// <inheritdoc />
	public void DoubleClickNode(string nodeKey) => InvokeNodeAction(SapGuiMembers.DOUBLE_CLICK_NODE, nodeKey);

	/// <inheritdoc />
	public IReadOnlyList<string> GetColumnNames() => Dispatcher.ReadStrings(Dispatcher.Invoke(ComObject, SapGuiMembers.GET_COLUMN_NAMES));

	/// <inheritdoc />
	public void SelectItem(string nodeKey, string itemName) => InvokeItemAction(SapGuiMembers.SELECT_ITEM, nodeKey, itemName);

	/// <inheritdoc />
	public void DoubleClickItem(string nodeKey, string itemName) => InvokeItemAction(SapGuiMembers.DOUBLE_CLICK_ITEM, nodeKey, itemName);

	/// <inheritdoc />
	public void PressItemButton(string nodeKey, string itemName) => InvokeItemAction(SapGuiMembers.PRESS_BUTTON, nodeKey, itemName);

	/// <inheritdoc />
	public void ClickItemLink(string nodeKey, string itemName) => InvokeItemAction(SapGuiMembers.CLICK_LINK, nodeKey, itemName);

	/// <inheritdoc />
	public bool IsItemChecked(string nodeKey, string itemName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeKey);
		ArgumentException.ThrowIfNullOrWhiteSpace(itemName);

		return Convert.ToBoolean(Dispatcher.Invoke(ComObject, SapGuiMembers.GET_CHECK_BOX_STATE, nodeKey, itemName), CultureInfo.InvariantCulture);
	}

	/// <inheritdoc />
	public void SetItemChecked(string nodeKey, string itemName, bool isChecked) => InvokeItemAction(SapGuiMembers.CHANGE_CHECK_BOX, nodeKey, itemName, isChecked);

	private void InvokeItemAction(string member, string nodeKey, string itemName, params object[] arguments)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeKey);
		ArgumentException.ThrowIfNullOrWhiteSpace(itemName);

		Dispatcher.Invoke(ComObject, member, [nodeKey, itemName, .. arguments]);
		WaitReady();
	}

	private void InvokeNodeAction(string member, string nodeKey)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeKey);

		Dispatcher.Invoke(ComObject, member, nodeKey);
		WaitReady();
	}
}
