// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiToolbarControl"/>.
/// </summary>
internal sealed class SapGuiToolbarControl : SapGuiComponent, ISapGuiToolbarControl
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiToolbarControl"/> class.
	/// </summary>
	/// <param name="session">The session that tracks the COM object.</param>
	/// <param name="comObject">The component COM object.</param>
	/// <param name="componentType">The component type that SAP GUI reported.</param>
	internal SapGuiToolbarControl(SapGuiSession session, object comObject, SapGuiComponentType componentType)
		: base(session, comObject, componentType)
	{
	}

	/// <inheritdoc />
	public IReadOnlyList<string> ButtonIds
	{
		get
		{
			int count = Dispatcher.GetInt32(ComObject, SapGuiMembers.BUTTON_COUNT);
			List<string> ids = new(count);
			for (int position = 0; position < count; position++)
			{
				ids.Add(Convert.ToString(Dispatcher.Invoke(ComObject, SapGuiMembers.GET_BUTTON_ID, position), CultureInfo.InvariantCulture) ?? string.Empty);
			}

			return ids;
		}
	}

	/// <inheritdoc />
	public void PressButton(string buttonId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(buttonId);

		Dispatcher.Invoke(ComObject, SapGuiMembers.PRESS_BUTTON, buttonId);
		WaitReady();
	}

	/// <inheritdoc />
	public void SelectMenuItem(string buttonId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(buttonId);

		Dispatcher.Invoke(ComObject, SapGuiMembers.SELECT_MENU_ITEM, buttonId);
		WaitReady();
	}
}
