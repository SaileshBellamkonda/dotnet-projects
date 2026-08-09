// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Where the pages of an application become interactive. One value holds for the whole application.
/// </summary>
public enum UiRenderMode
{
	/// <summary>Pages are interactive over a connection to the server, which makes the API calls itself.</summary>
	Server,

	/// <summary>Pages are interactive in the browser; the server keeps the sign-in and forwards the API calls.</summary>
	WebAssembly,
}
