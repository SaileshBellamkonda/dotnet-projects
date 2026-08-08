// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiCheckBox"/>.
/// </summary>
internal sealed class SapGuiCheckBox : SapGuiComponent, ISapGuiCheckBox
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiCheckBox"/> class.
	/// </summary>
	/// <param name="session">The session that tracks the COM object.</param>
	/// <param name="comObject">The component COM object.</param>
	/// <param name="componentType">The component type that SAP GUI reported.</param>
	internal SapGuiCheckBox(SapGuiSession session, object comObject, SapGuiComponentType componentType)
		: base(session, comObject, componentType)
	{
	}

	/// <inheritdoc />
	public bool IsSelected
	{
		get => Dispatcher.GetBoolean(ComObject, SapGuiMembers.SELECTED);
		set
		{
			Dispatcher.SetProperty(ComObject, SapGuiMembers.SELECTED, value);
			WaitReady();
		}
	}
}
