// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiTextField"/> for text, combo-text, password, and command fields.
/// </summary>
internal sealed class SapGuiTextField : SapGuiComponent, ISapGuiTextField
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiTextField"/> class.
	/// </summary>
	/// <param name="session">The session that tracks the COM object.</param>
	/// <param name="comObject">The component COM object.</param>
	/// <param name="componentType">The component type that SAP GUI reported.</param>
	internal SapGuiTextField(SapGuiSession session, object comObject, SapGuiComponentType componentType)
		: base(session, comObject, componentType)
	{
	}

	/// <inheritdoc />
	public string DisplayedText => Dispatcher.GetString(ComObject, SapGuiMembers.DISPLAYED_TEXT);

	/// <inheritdoc />
	public int MaxLength => Dispatcher.GetInt32(ComObject, SapGuiMembers.MAX_LENGTH);

	/// <inheritdoc />
	public bool IsRequired => Dispatcher.GetBoolean(ComObject, SapGuiMembers.REQUIRED);

	/// <inheritdoc />
	public bool IsNumerical => Dispatcher.GetBoolean(ComObject, SapGuiMembers.NUMERICAL);

	/// <inheritdoc />
	public int CaretPosition
	{
		get => Dispatcher.GetInt32(ComObject, SapGuiMembers.CARET_POSITION);
		set => Dispatcher.SetProperty(ComObject, SapGuiMembers.CARET_POSITION, value);
	}

	/// <inheritdoc />
	public ISapGuiValueHelp OpenValueHelp(bool skipRestrictions = true)
	{
		string id = Id;
		SetFocus();
		Session.SendVKey(SapGuiVKey.F4);
		ISapGuiPopup popup = Session.GetPopup() ?? throw Session.Failed(new SapGuiException($"No value help dialog opened for '{id}'.") { MemberName = SapGuiMembers.SEND_V_KEY });

		// SAP's dialog help first asks for search restrictions; its tab strip has this ID on every system.
		if (skipRestrictions && Session.TryFindById($"{popup.Id}/usr/tabsG_SELONETABSTRIP", out ISapGuiTabStrip? _))
		{
			Session.PressEnter();
			if (Session.GetPopup() is null)
			{
				throw Session.Failed(new SapGuiException($"The value help of '{id}' closed without a hit list; the status bar says: {Session.StatusBar.Text}") { MemberName = SapGuiMembers.SEND_V_KEY });
			}
		}

		return new SapGuiValueHelp(Session);
	}
}
