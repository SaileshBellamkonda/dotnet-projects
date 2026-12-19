// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// A tab strip.
/// </summary>
internal sealed class SapGuiTabStrip : SapGuiComponent, ISapGuiTabStrip
{
	/// <summary>Initializes a new instance of the <see cref="SapGuiTabStrip"/> class.</summary>
	/// <param name="session">The session that owns the component.</param>
	/// <param name="comObject">The COM component.</param>
	/// <param name="componentType">The component type.</param>
	internal SapGuiTabStrip(SapGuiSession session, object comObject, SapGuiComponentType componentType)
		: base(session, comObject, componentType)
	{
	}

	/// <inheritdoc />
	public IReadOnlyList<string> TabTitles
	{
		get
		{
			List<object> tabs = Dispatcher.GetChildren(ComObject);
			try
			{
				return [.. tabs.Select(Title)];
			}
			finally
			{
				Dispatcher.ReleaseAll(tabs);
			}
		}
	}

	/// <inheritdoc />
	public string SelectedTab
	{
		get
		{
			object? tab = Dispatcher.GetProperty(ComObject, SapGuiMembers.SELECTED_TAB);
			if (tab is null)
			{
				return string.Empty;
			}

			try
			{
				return Title(tab);
			}
			finally
			{
				Dispatcher.Release(tab);
			}
		}
	}

	/// <inheritdoc />
	public void SelectTab(string title)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(title);

		string id = Id;
		List<object> tabs = Dispatcher.GetChildren(ComObject);
		try
		{
			object tab = tabs.Find(candidate => string.Equals(Title(candidate), title, StringComparison.OrdinalIgnoreCase))
				?? throw Session.Failed(new SapGuiComponentNotFoundException($"The tab strip has no tab with the title '{title}'.") { ComponentId = id });
			Dispatcher.Invoke(tab, SapGuiMembers.SELECT);
		}
		finally
		{
			Dispatcher.ReleaseAll(tabs);
		}

		WaitReady();
	}

	private string Title(object tab) => Dispatcher.GetString(tab, SapGuiMembers.TEXT).Trim();
}
