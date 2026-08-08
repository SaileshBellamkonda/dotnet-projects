// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Exceptions;

/// <summary>
/// The error raised when no component with the requested ID exists on the current screen.
/// </summary>
/// <remarks>
/// <para>
/// The non-throwing alternative is <see cref="ISapGuiSession.TryFindById{T}"/>. The screen changes with every server round-trip, so a component that existed before a
/// navigation may be gone afterwards.
/// </para>
/// </remarks>
public class SapGuiComponentNotFoundException : SapGuiException
{
	/// <summary>Initializes a new instance of the <see cref="SapGuiComponentNotFoundException"/> class.</summary>
	public SapGuiComponentNotFoundException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiComponentNotFoundException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public SapGuiComponentNotFoundException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiComponentNotFoundException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public SapGuiComponentNotFoundException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Gets the component ID that was looked up.
	/// </summary>
	/// <value>The ID, for example <c>wnd[0]/usr/txtRSYST-BNAME</c>; empty when the exception was created without one.</value>
	public string ComponentId { get; init; } = string.Empty;
}
