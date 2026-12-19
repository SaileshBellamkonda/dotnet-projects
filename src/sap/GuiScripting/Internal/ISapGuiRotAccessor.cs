// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Looks up a running COM object in the Running Object Table (ROT) by display name.
/// </summary>
/// <remarks>
/// <para>
/// SAP GUI registers a ROT moniker, not a class object, so the classic <c>GetActiveObject</c> path is not available on .NET. This seam lets tests inject a fake object.
/// </para>
/// </remarks>
internal interface ISapGuiRotAccessor
{
	/// <summary>
	/// Finds a running object by display name.
	/// </summary>
	/// <param name="displayName">The display name to match, compared case-insensitively and ignoring a leading <c>!</c>.</param>
	/// <returns>The object, which the caller releases, or <see langword="null"/> when no running object has that name.</returns>
	object? TryGetObject(string displayName);
}
