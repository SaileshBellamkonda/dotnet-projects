// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// An object that only has properties, such as the session information or a table cell.
/// </summary>
internal sealed class MockValues(Dictionary<string, object?> values, Action<string, object?>? written = null) : MockComObject
{
	internal override object? Get(string member, object?[] args) => values.TryGetValue(member, out object? value) ? value : base.Get(member, args);

	internal override void Set(string member, object? value)
	{
		if (written is null || !values.ContainsKey(member))
		{
			base.Set(member, value);
			return;
		}

		values[member] = value;
		written(member, value);
	}
}
