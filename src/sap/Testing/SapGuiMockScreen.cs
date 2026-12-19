// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Testing.Internal;

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// A window of the mocked SAP system: the screen of the main window, or a popup.
/// </summary>
/// <remarks>
/// <para>
/// Controls are declared by their ID, for example <c>usr/txtRSYST-BNAME</c>; the window part (<c>wnd[0]/</c>) may be written or left out. The containers that the ID names
/// are created with the control.
/// </para>
/// </remarks>
public sealed partial class SapGuiMockScreen
{
	private readonly Dictionary<string, SapGuiMockElement> _elements = new(StringComparer.Ordinal);
	private readonly List<SapGuiMockElement> _order = [];
	private readonly List<SapGuiMockSetup> _setups = [];
	private readonly HashSet<SapGuiVKey> _disallowedKeys = [];

	internal SapGuiMockScreen(string name, bool isPopup)
	{
		Name = name;
		IsPopup = isPopup;
		Title = name;

		// The library searches these two, so every window has them.
		Container("usr");
		Container("tbar[0]");
	}

	/// <summary>Gets the name of the screen.</summary>
	/// <value>The name given at creation.</value>
	public string Name { get; }

	/// <summary>Gets a value indicating whether the window is a popup.</summary>
	/// <value><see langword="true"/> for a popup.</value>
	public bool IsPopup { get; }

	/// <summary>Gets or sets the window title.</summary>
	/// <value>The default is the name.</value>
	public string Title { get; set; }

	/// <summary>Gets or sets the message text of a popup.</summary>
	/// <value>The text.</value>
	public string Message { get; set; } = string.Empty;

	/// <summary>Gets or sets the ABAP program that sessions report on this screen.</summary>
	/// <value>The default is <c>SAPLMOCK</c>.</value>
	public string Program { get; set; } = "SAPLMOCK";

	/// <summary>Gets or sets the screen number that sessions report on this screen.</summary>
	/// <value>The default is 100.</value>
	public int ScreenNumber { get; set; } = 100;

	internal string? TransactionCode { get; set; }

	internal IReadOnlyList<SapGuiMockElement> Elements => _order;

	/// <summary>Gets a control that was declared before.</summary>
	/// <param name="id">The component ID.</param>
	/// <returns>The control.</returns>
	/// <exception cref="ArgumentException">Thrown when the screen has no such control.</exception>
	public SapGuiMockElement Element(string id)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);

		return Find(MockIds.Relative(id)) ?? throw new ArgumentException($"The screen '{Name}' has no component '{id}'.", nameof(id));
	}

	/// <summary>Says what happens on an action while this screen is the active window.</summary>
	/// <param name="action">The action, or a pattern without an argument.</param>
	/// <returns>The set-up to add effects to.</returns>
	public SapGuiMockSetup Setup(SapGuiMockAction action)
	{
		ArgumentNullException.ThrowIfNull(action);

		SapGuiMockSetup setup = new(action);
		_setups.Add(setup);
		return setup;
	}

	/// <summary>Removes a virtual key from the keys that the screen allows.</summary>
	/// <param name="key">The key.</param>
	/// <returns>This screen.</returns>
	public SapGuiMockScreen DisallowKey(SapGuiVKey key)
	{
		_disallowedKeys.Add(key);
		return this;
	}

	internal bool Allows(SapGuiVKey key) => !_disallowedKeys.Contains(key);

	internal SapGuiMockSetup? FindSetup(SapGuiMockAction action) => _setups.FindLast(setup => setup.Action.Matches(action));

	internal SapGuiMockElement? Find(string path) => _elements.GetValueOrDefault(path);

	internal IEnumerable<SapGuiMockElement> ChildrenOf(string path) =>
		_order.Where(element => string.Equals(MockIds.Parent(element.Id), path, StringComparison.Ordinal));
}
