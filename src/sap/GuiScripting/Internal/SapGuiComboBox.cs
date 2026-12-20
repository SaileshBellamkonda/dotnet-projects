// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiComboBox"/>.
/// </summary>
internal sealed class SapGuiComboBox : SapGuiComponent, ISapGuiComboBox
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiComboBox"/> class.
	/// </summary>
	/// <param name="session">The session that tracks the COM object.</param>
	/// <param name="comObject">The component COM object.</param>
	/// <param name="componentType">The component type that SAP GUI reported.</param>
	internal SapGuiComboBox(SapGuiSession session, object comObject, SapGuiComponentType componentType)
		: base(session, comObject, componentType)
	{
	}

	/// <inheritdoc />
	public string Key
	{
		get => Dispatcher.GetString(ComObject, SapGuiMembers.KEY);
		set
		{
			Dispatcher.SetProperty(ComObject, SapGuiMembers.KEY, value);
			WaitReady();
		}
	}

	/// <inheritdoc />
	public string Value
	{
		get => Dispatcher.GetString(ComObject, SapGuiMembers.VALUE);
		set
		{
			Dispatcher.SetProperty(ComObject, SapGuiMembers.VALUE, value);
			WaitReady();
		}
	}

	/// <inheritdoc />
	public IReadOnlyList<SapGuiComboBoxEntry> Entries
	{
		get
		{
			List<object?> items = Dispatcher.ReadCollection(Dispatcher.GetProperty(ComObject, SapGuiMembers.ENTRIES));
			try
			{
				List<SapGuiComboBoxEntry> entries = new(items.Count);
				foreach (object? item in items)
				{
					if (item is not null)
					{
						entries.Add(new SapGuiComboBoxEntry(Dispatcher.GetString(item, SapGuiMembers.KEY), Dispatcher.GetString(item, SapGuiMembers.VALUE)));
					}
				}

				return entries;
			}
			finally
			{
				Dispatcher.ReleaseAll(items.OfType<object>());
			}
		}
	}
}
