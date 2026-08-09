// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Theme;

using Microsoft.AspNetCore.Components;

namespace GoldBull.Ui.Shell;

/// <summary>
/// What a host sets about the shell.
/// </summary>
/// <remarks>
/// <para>
/// Configured through <see cref="UiShellServiceCollectionExtensions.AddUiShell"/>. A host with a browser project sets the
/// same values there, because the browser renders the layout from its own services. <see cref="UseFontCdn"/> and
/// <see cref="FaviconPath"/> are about the document, which only the server renders, so the server's value counts.
/// <see cref="Appearance"/> counts on both sides: the server renders it into the page and the menu offers it.
/// </para>
/// <para>
/// The slots are rendered inside the layout, so components in them get the services of the current user.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// builder.Services.AddUiShell(o =>
/// {
///     o.ProductName = "Contoso Ops";
///     o.StartPage = "reports";
/// });
/// </code>
/// </example>
public sealed class UiShellOptions
{
	/// <summary>
	/// Gets or sets the name of the application, shown in the top bar and as the default page title.
	/// </summary>
	/// <value>The name; <c>Application</c> by default.</value>
	public string ProductName { get; set; } = "Application";

	/// <summary>
	/// Gets or sets the address of an image shown beside the name.
	/// </summary>
	/// <value>A reference relative to the application base, such as <c>logo.svg</c>, or <see langword="null"/> for none.</value>
	public string? LogoPath { get; set; }

	/// <summary>
	/// Gets or sets the address of the icon that browsers show for the application, in the tab and in bookmarks.
	/// </summary>
	/// <value>
	/// A reference relative to the application base, such as <c>favicon.png</c>; <see langword="null"/>, the default, for the
	/// neutral icon that this package serves; an empty string for no icon.
	/// </value>
	/// <remarks>
	/// The document always links an icon, because a browser that finds none asks the server for <c>/favicon.ico</c>, which
	/// the shell does not serve, and reports the failed request. An empty string links an empty icon (<c>data:,</c>), so
	/// that the browser asks for none. The document is rendered by the server only, so the server's value counts.
	/// </remarks>
	public string? FaviconPath { get; set; }

	/// <summary>
	/// Gets what a user can choose about the look of the application, and what applies without a choice.
	/// </summary>
	/// <value>Every mode, scheme, style, base colour and radius of the shell, with its own scheme as the default.</value>
	public ShellAppearanceOptions Appearance { get; } = new();

	/// <summary>
	/// Gets or sets whether browsers load the fonts of the shell from Google Fonts, with the copies in this package
	/// as the fallback.
	/// </summary>
	/// <value>
	/// <see langword="false"/> by default: the fonts come from the application alone. <see langword="true"/> opts in to the
	/// font service.
	/// </value>
	/// <remarks>
	/// <para>
	/// With <see langword="false"/> the document names no address of Google. The configuration value <c>Ui:UseFontCdn</c>
	/// (<c>true</c> or <c>false</c>) sets it too; code wins. It does not follow <see cref="Appearance"/>: a scheme with
	/// other fonts has no use for the font service.
	/// </para>
	/// <para>
	/// Turned on, the browser of every user contacts Google: it asks <c>https://fonts.googleapis.com</c> for the style
	/// sheet and <c>https://fonts.gstatic.com</c> for the font files, and so Google learns the address of the user. A
	/// <c>Content-Security-Policy</c> has to allow the first under <c>style-src</c> and the second under <c>font-src</c>.
	/// The copies in the package apply when either does not answer, when such a policy refuses it, and when the browser runs
	/// no scripts.
	/// </para>
	/// </remarks>
	public bool UseFontCdn { get; set; }

	/// <summary>
	/// Gets or sets the page that the root address of the application leads to.
	/// </summary>
	/// <value>A reference relative to the application base, such as <c>reports</c>, or <see langword="null"/> to show the name of the application there.</value>
	/// <remarks>
	/// The shell owns the root address, so a module's home page has an address of its own and is named here.
	/// </remarks>
	public string? StartPage { get; set; }

	/// <summary>
	/// Gets or sets how the pages become interactive.
	/// </summary>
	/// <value>Interactive server rendering by default.</value>
	public IComponentRenderMode RenderMode { get; set; } = Microsoft.AspNetCore.Components.Web.RenderMode.InteractiveServer;

	/// <summary>
	/// Gets or sets content at the end of the top bar, before the appearance and user menus.
	/// </summary>
	/// <value>The content, or <see langword="null"/> for none.</value>
	public RenderFragment? AppBarEnd { get; set; }

	/// <summary>
	/// Gets or sets content above the navigation.
	/// </summary>
	/// <value>The content, or <see langword="null"/> for none.</value>
	public RenderFragment? NavHeader { get; set; }

	/// <summary>
	/// Gets or sets content below the navigation.
	/// </summary>
	/// <value>The content, or <see langword="null"/> for none.</value>
	public RenderFragment? NavFooter { get; set; }

	/// <summary>
	/// Gets or sets the content of the page footer.
	/// </summary>
	/// <value>The content, or <see langword="null"/> for no footer.</value>
	public RenderFragment? Footer { get; set; }
}
