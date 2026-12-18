// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Server.Headers;

/// <summary>
/// The security headers a shell host sends with every response, read from the <c>Ui:SecurityHeaders</c> configuration section.
/// </summary>
/// <remarks>
/// <para>
/// These settings live in <c>Ui.Shell.Server</c> and not in <c>UiShellOptions</c>, because <c>Ui.Shell</c> is browser-safe and
/// has no notion of an HTTP response. The headers are sent by <c>UiSecurityHeadersMiddleware</c>, which
/// <c>MapUiShellServer</c> puts first in the pipeline. A header that the response already carries is never overwritten, and a
/// header whose option is <see langword="null"/> or empty is not sent.
/// </para>
/// <para>
/// The default <see cref="ContentSecurityPolicy"/> lets scripts run only when they are files of the host itself or carry the
/// nonce of the request, and allows no inline style element; only the <c>style</c> attribute is permitted, because the
/// component library sets inline styles from script. A host that loads the web fonts from a content delivery network lists
/// that network in <see cref="AdditionalStyleSources"/> and <see cref="AdditionalFontSources"/>. Both lists, and the
/// WebAssembly source below, are applied to the default policy only: a host that sets its own policy writes them in it.
/// </para>
/// <para>
/// An unknown <see cref="FrameOptions"/>, or a policy that names a <c>nonce-</c> source without the <c>{nonce}</c>
/// placeholder, stops the host while it starts, with a message that names the key.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// "Ui": { "SecurityHeaders": {
///   "FrameOptions": "SAMEORIGIN",
///   "StrictTransportSecurity": "max-age=31536000; includeSubDomains",
///   "AdditionalStyleSources": [ "https://fonts.googleapis.com" ],
///   "AdditionalFontSources": [ "https://fonts.gstatic.com" ]
/// } }
/// </code>
/// </example>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public sealed class UiSecurityHeadersOptions
{
	/// <summary>The configuration section.</summary>
	public const string SECTION = "Ui:SecurityHeaders";

	/// <summary>The key under which the middleware stores the nonce of the request in <c>HttpContext.Items</c>.</summary>
	public const string NONCE_ITEM_KEY = "GoldBull.Ui.Shell.Server.CspNonce";

	/// <summary>The placeholder that a policy uses for the nonce of the request.</summary>
	public const string NONCE_PLACEHOLDER = "{nonce}";

	/// <summary>
	/// The built-in policy, a template with <see cref="NONCE_PLACEHOLDER"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// <c>form-action</c> is left out deliberately: a sign-in form posts to the identity provider, and the browsers
	/// disagree about whether the redirects that follow count against the directive.
	/// </para>
	/// <para>
	/// Additions found by running the shell in real browsers are recorded here, each with its reason:
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// <c>style-src</c> also names the nonce of the request, for the style element of the code editor (CodeMirror). The
	/// editor creates a style element with rules that depend on its extensions, so no hash could name them. The shell
	/// document hands the nonce to the editor in <c>window.lumeoCdn.cspNonce</c>, which the vendored copy of
	/// <c>@codemirror/view</c> reads for its <c>cspNonce</c> facet (the change is one marked line, kept by the vendor script).
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <c>style-src</c> names the hash of one style element. The component kit (Lumeo 5.19.0, <c>js/components.js</c>)
	/// adds a style element with a fixed text to the document when it loads, to give draggable elements
	/// <c>touch-action: none</c>; a browser blocks it under a policy that allows only the files of the host. The hash is that of
	/// the exact text, so nothing else can be added by it, and it is not <c>unsafe-inline</c>. A new version of the kit that
	/// changes the text needs a new hash; the browser test of the security policy fails and names the hash the browser
	/// computed.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <c>connect-src</c> names the origin of the identity provider when the host signs in with OpenID Connect. With the
	/// WebAssembly render mode a link to the sign-in address is followed by a request of the page, which the host answers
	/// with a redirect to the identity provider; the policy checks that redirect too, and refusing it left the page on the
	/// sign-in address with a page that was not found, where the browser otherwise falls back to loading the address.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public const string DEFAULT_CONTENT_SECURITY_POLICY =
		"default-src 'self'; script-src 'self' 'nonce-{nonce}'; " + STYLE_DIRECTIVE + "; style-src-attr 'unsafe-inline'; img-src 'self' data:; "
		+ FONT_DIRECTIVE + "; " + CONNECT_DIRECTIVE + "; object-src 'none'; base-uri 'self'; frame-ancestors 'none'";

	/// <summary>The <c>style-src</c> directive of the default policy.</summary>
	internal const string STYLE_DIRECTIVE = "style-src 'self' 'nonce-{nonce}' 'sha256-iZBb4/JIUBq1UClLM2v59LHtawQys+tTA5hL/Uoa3ek='";

	/// <summary>The <c>connect-src</c> directive of the default policy.</summary>
	internal const string CONNECT_DIRECTIVE = "connect-src 'self'";

	/// <summary>The <c>font-src</c> directive of the default policy.</summary>
	internal const string FONT_DIRECTIVE = "font-src 'self' data:";

	/// <summary>
	/// Gets or sets whether the headers are sent at all.
	/// </summary>
	/// <value><see langword="true"/> by default.</value>
	public bool Enabled { get; set; } = true;

	/// <summary>
	/// Gets or sets the value of <c>X-Content-Type-Options</c>.
	/// </summary>
	/// <value><c>nosniff</c> by default; <see langword="null"/> or empty sends no header.</value>
	public string? ContentTypeOptions { get; set; } = "nosniff";

	/// <summary>
	/// Gets or sets the value of <c>Referrer-Policy</c>.
	/// </summary>
	/// <value><c>strict-origin-when-cross-origin</c> by default; <see langword="null"/> or empty sends no header.</value>
	public string? ReferrerPolicy { get; set; } = "strict-origin-when-cross-origin";

	/// <summary>
	/// Gets or sets the value of <c>X-Frame-Options</c>.
	/// </summary>
	/// <value><c>DENY</c> by default; <c>SAMEORIGIN</c>, or <see langword="null"/> or empty for no header.</value>
	public string? FrameOptions { get; set; } = "DENY";

	/// <summary>
	/// Gets or sets the value of <c>Strict-Transport-Security</c>.
	/// </summary>
	/// <value>
	/// <c>max-age=31536000</c> by default, without <c>includeSubDomains</c> or <c>preload</c>, which commit a whole domain;
	/// <see langword="null"/> or empty sends no header. It is sent only for a request over HTTPS and outside the Development
	/// environment.
	/// </value>
	public string? StrictTransportSecurity { get; set; } = "max-age=31536000";

	/// <summary>
	/// Gets or sets the value of <c>Content-Security-Policy</c>.
	/// </summary>
	/// <value>
	/// <see cref="DEFAULT_CONTENT_SECURITY_POLICY"/> by default; <see langword="null"/> or empty sends no header. Every
	/// <see cref="NONCE_PLACEHOLDER"/> is replaced by the nonce of the request.
	/// </value>
	public string? ContentSecurityPolicy { get; set; } = DEFAULT_CONTENT_SECURITY_POLICY;

	/// <summary>
	/// Gets the sources that the default policy allows for stylesheets besides the host itself.
	/// </summary>
	/// <value>Sources such as <c>https://fonts.googleapis.com</c>; empty by default.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append values.")]
	public List<string> AdditionalStyleSources { get; } = [];

	/// <summary>
	/// Gets the sources that the default policy allows for fonts besides the host itself.
	/// </summary>
	/// <value>Sources such as <c>https://fonts.gstatic.com</c>; empty by default.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append values.")]
	public List<string> AdditionalFontSources { get; } = [];

	/// <summary>
	/// Gets the reason these options cannot be used.
	/// </summary>
	/// <returns>The message that names the key, or <see langword="null"/> when the options are valid.</returns>
	internal string? Validate()
	{
		if (!string.IsNullOrEmpty(FrameOptions)
			&& !string.Equals(FrameOptions, "DENY", StringComparison.OrdinalIgnoreCase)
			&& !string.Equals(FrameOptions, "SAMEORIGIN", StringComparison.OrdinalIgnoreCase))
		{
			return $"{SECTION}:FrameOptions is '{FrameOptions}'; it has to be DENY, SAMEORIGIN or empty.";
		}

		if (!string.IsNullOrEmpty(ContentSecurityPolicy)
			&& ContentSecurityPolicy.Contains("nonce-", StringComparison.OrdinalIgnoreCase)
			&& !ContentSecurityPolicy.Contains(NONCE_PLACEHOLDER, StringComparison.Ordinal))
		{
			return $"{SECTION}:ContentSecurityPolicy names a nonce- source without the {NONCE_PLACEHOLDER} placeholder, so no request could ever match it.";
		}

		foreach (string source in AdditionalStyleSources.Concat(AdditionalFontSources))
		{
			if (string.IsNullOrWhiteSpace(source) || source.Any(static character => char.IsWhiteSpace(character) || character is ';' or ','))
			{
				return $"{SECTION}:AdditionalStyleSources and {SECTION}:AdditionalFontSources hold '{source}', which is not one source.";
			}
		}

		return null;
	}
}
