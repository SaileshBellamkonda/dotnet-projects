// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Names the icon that browsers show for the application, for the pages that the server half writes itself.
/// </summary>
/// <remarks>
/// <para>
/// A browser that finds no linked icon asks the server for <c>/favicon.ico</c>, which a shell does not serve, and reports
/// the failed request. The document of a shell links an icon, but the confirmation of a sign-out and the page for a
/// refused user are written by the server half, which does not know the shell. A shell registers this so that those pages
/// link the icon of its document.
/// </para>
/// <para>
/// Without a registration the pages link an empty icon (<c>data:,</c>), so that the browser asks for none.
/// </para>
/// </remarks>
public interface IUiDocumentIcon
{
	/// <summary>
	/// Gets the address of the icon.
	/// </summary>
	/// <value>
	/// An address as the <c>href</c> of a <c>link</c> in a document with <c>&lt;base href&gt;</c> at the application base:
	/// relative to the application base, or absolute, such as <c>data:,</c> for an empty icon.
	/// </value>
	string Href { get; }

	/// <summary>
	/// Gets the media type of the icon.
	/// </summary>
	/// <value>The media type, or <see langword="null"/> when it is not known and the browser finds it out.</value>
	string? MediaType { get; }
}
