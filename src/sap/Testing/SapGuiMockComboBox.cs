// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Testing.Internal;

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// A combo box of a mocked screen.
/// </summary>
public sealed class SapGuiMockComboBox : SapGuiMockElement
{
	private readonly List<(string Key, string Value)> _entries = [];

	internal SapGuiMockComboBox(string id)
		: base(id, SapGuiComponentType.ComboBox)
	{
	}

	/// <summary>Gets or sets the key of the selected entry.</summary>
	/// <value>The key, or an empty string without a selection.</value>
	public string SelectedKey { get; set; } = string.Empty;

	/// <summary>Gets the text of the selected entry.</summary>
	/// <value>The text, or an empty string without a selection.</value>
	public string SelectedValue => _entries.Find(entry => string.Equals(entry.Key, SelectedKey, StringComparison.Ordinal)).Value ?? string.Empty;

	/// <summary>Adds an entry.</summary>
	/// <param name="key">The key.</param>
	/// <param name="value">The text shown.</param>
	/// <returns>This combo box.</returns>
	public SapGuiMockComboBox AddEntry(string key, string value)
	{
		ArgumentNullException.ThrowIfNull(key);
		ArgumentNullException.ThrowIfNull(value);
		_entries.Add((key, value));
		return this;
	}

	internal override object? Get(MockElementCall call) => call.Member switch
	{
		"Key" => SelectedKey,
		"Value" => SelectedValue,
		"Entries" => new MockCollection([.. _entries.Select(static entry => new MockValues(new() { ["Key"] = entry.Key, ["Value"] = entry.Value }))]),
		_ => base.Get(call),
	};

	internal override void Set(MockElementCall call, object? value)
	{
		if (call.Member is not ("Key" or "Value"))
		{
			base.Set(call, value);
			return;
		}

		ThrowIfReadOnly(call);
		string wanted = MockComObject.Text(value);
		bool byKey = call.Member == "Key";
		int index = _entries.FindIndex(entry => string.Equals(byKey ? entry.Key : entry.Value, wanted, StringComparison.Ordinal));
		if (index < 0)
		{
			throw call.InvalidArgument($"the combo box has no entry '{wanted}'.");
		}

		SelectedKey = _entries[index].Key;
		call.Input(SelectedKey);
		call.RoundTrip(SapGuiMockAction.Select(call.FullId, SelectedKey), hasDefault: true);
	}
}
