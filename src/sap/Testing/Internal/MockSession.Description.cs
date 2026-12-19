// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

internal sealed partial class MockSession
{
	// The active window in the form of SapGuiScreenCapture.ToString, read from the mock itself so that it records no action.
	internal void Describe(StringBuilder text, bool includeValues)
	{
		SapGuiMockScreen screen = ActiveScreen;
		text.Append(CultureInfo.InvariantCulture, $"Session {Id}: window '{screen.Title}'; transaction {_transaction}; program {screen.Program} {screen.ScreenNumber}");
		if (screen.Message.Length > 0)
		{
			text.AppendLine().Append("Popup: ").Append(screen.Message);
		}

		if (Status.Text.Length > 0)
		{
			text.AppendLine().Append(CultureInfo.InvariantCulture, $"Status {Status.Type}: {Status.Text}");
		}

		foreach (SapGuiMockElement element in screen.Elements)
		{
			bool holdsValue = element.Type is SapGuiComponentType.TextField or SapGuiComponentType.CTextField or SapGuiComponentType.ComboBox or SapGuiComponentType.OkCodeField
				or SapGuiComponentType.Shell;
			bool shown = element.Type != SapGuiComponentType.PasswordField && (includeValues || !holdsValue);
			text.AppendLine().Append(CultureInfo.InvariantCulture, $"  {element.Type} {element.Id} '{(shown ? element.Text : string.Empty)}'");
		}
	}
}
