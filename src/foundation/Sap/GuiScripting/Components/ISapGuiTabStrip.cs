// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A tab strip.
/// </summary>
/// <remarks>
/// <para>
/// Selecting a tab is a server round-trip, so components that were found before it must be found again.
/// </para>
/// </remarks>
public interface ISapGuiTabStrip : ISapGuiComponent
{
	/// <summary>
	/// Gets the titles of the tabs.
	/// </summary>
	/// <value>The titles in display order, in the logon language.</value>
	IReadOnlyList<string> TabTitles { get; }

	/// <summary>
	/// Gets the title of the selected tab.
	/// </summary>
	/// <value>The title; empty when no tab is selected.</value>
	string SelectedTab { get; }

	/// <summary>
	/// Selects a tab by its title.
	/// </summary>
	/// <param name="title">The tab title, compared without regard to case.</param>
	void SelectTab(string title);
}
