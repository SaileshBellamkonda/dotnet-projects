// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// How a <see cref="SapGuiMock"/> treats an action that has no set-up.
/// </summary>
public enum SapGuiMockBehavior
{
	/// <summary>The action is recorded and changes nothing beyond what SAP GUI would do by itself.</summary>
	Loose = 0,

	/// <summary>A round-trip to the server without a set-up raises a <see cref="SapGuiMockException"/>.</summary>
	Strict = 1,
}
