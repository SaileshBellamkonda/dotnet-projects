// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// The image format that <see cref="ISapGuiWindow.HardCopy"/> produces.
/// </summary>
/// <remarks>
/// <para>
/// The values equal SAP's <c>GuiImageType</c>. The type library also names a GIF value, but it shares the value of PNG, so no separate member exists.
/// </para>
/// </remarks>
public enum SapGuiImageFormat
{
	/// <summary>Windows bitmap.</summary>
	Bmp = 0,

	/// <summary>JPEG.</summary>
	Jpeg = 1,

	/// <summary>Portable Network Graphics.</summary>
	Png = 2,
}
