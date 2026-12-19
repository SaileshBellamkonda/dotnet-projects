// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// The vertical scrollbar of a table control.
/// </summary>
internal sealed class MockScrollbar(Func<int> position, Action<int> scroll, Func<int> maximum) : MockComObject
{
	internal override object? Get(string member, object?[] args) => member switch
	{
		"Position" => position(),
		"Maximum" => maximum(),
		_ => base.Get(member, args),
	};

	internal override void Set(string member, object? value)
	{
		if (member != "Position")
		{
			base.Set(member, value);
			return;
		}

		scroll(Number(value));
	}
}
