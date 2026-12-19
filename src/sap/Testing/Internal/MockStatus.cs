// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// The content of the status bar.
/// </summary>
internal sealed record MockStatus(SapGuiMessageType Type, string Text, string MessageId, string MessageNumber)
{
	internal static MockStatus None { get; } = new(SapGuiMessageType.None, string.Empty, string.Empty, string.Empty);
}
