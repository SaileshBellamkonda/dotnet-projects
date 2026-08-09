// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell;

/// <summary>
/// The icon that the document of the shell links, named for the pages that the server half writes itself, by the rules of
/// <see cref="UiShellOptions.FaviconPath"/>.
/// </summary>
/// <param name="options">The options of the shell.</param>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class ShellDocumentIcon(IOptions<UiShellOptions> options) : IUiDocumentIcon
{
	/// <summary>The address of the neutral icon that this package serves.</summary>
	public const string PACKAGE_ICON = "_content/GoldBull.Ui.Shell/favicon.svg";

	/// <summary>The media type of <see cref="PACKAGE_ICON"/>.</summary>
	public const string PACKAGE_ICON_MEDIA_TYPE = "image/svg+xml";

	/// <summary>The empty icon, which a browser takes without asking for anything.</summary>
	public const string EMPTY_ICON = "data:,";

	private string? ConfiguredPath => options.Value.FaviconPath;

	/// <inheritdoc/>
	public string Href => ConfiguredPath is null ? PACKAGE_ICON : string.IsNullOrWhiteSpace(ConfiguredPath) ? EMPTY_ICON : ConfiguredPath;

	/// <inheritdoc/>
	public string? MediaType => ConfiguredPath is null ? PACKAGE_ICON_MEDIA_TYPE : null;
}
