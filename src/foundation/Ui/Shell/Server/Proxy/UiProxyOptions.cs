// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ui.Shell.Server.SignIn;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;

using IPNetwork = System.Net.IPNetwork;

namespace GoldBull.Ui.Shell.Server.Proxy;

/// <summary>
/// The reverse proxies a shell host trusts, read from the <c>Ui:Proxy</c> configuration section.
/// </summary>
/// <remarks>
/// <para>
/// A proxy that terminates TLS, serves the application under a path prefix or answers for another host name tells the
/// application so in the <c>X-Forwarded-For</c>, <c>X-Forwarded-Proto</c>, <c>X-Forwarded-Host</c> and
/// <c>X-Forwarded-Prefix</c> headers. <see cref="UiShellServerHostApplicationBuilderExtensions.AddUiShellServer"/> applies
/// those headers, before the host redirects to HTTPS, handles exceptions or routes, and only when they come from a proxy
/// this section trusts: a header of any other sender is ignored.
/// </para>
/// <para>
/// A proxy on the same machine (the loopback addresses <c>::1</c> and <c>127.0.0.0/8</c>) is trusted by default, as in the
/// framework's own forwarded-headers middleware; <see cref="TrustLoopback"/> turns that off. Every other proxy has to be
/// named in <see cref="KnownProxies"/> or <see cref="KnownIPNetworks"/>, which add to the loopback addresses and never
/// replace them. Without a trusted address the headers are not applied at all.
/// </para>
/// <para>
/// A value that cannot be read stops the host while it starts, with a message that names the key.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// "Ui": { "Proxy": {
///   "KnownProxies": [ "10.0.0.5" ],
///   "KnownIPNetworks": [ "10.1.0.0/16" ],
///   "AllowedHosts": [ "apps.example.com" ],
///   "ForwardLimit": 1
/// } }
/// </code>
/// </example>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public sealed class UiProxyOptions
{
	/// <summary>The configuration section.</summary>
	public const string SECTION = "Ui:Proxy";

	/// <summary>
	/// Gets or sets the path prefix a proxy serves the application under.
	/// </summary>
	/// <value>
	/// A path that starts with one <c>/</c> and does not end with it, or <see langword="null"/> or empty for none; none by
	/// default. It holds no <c>?</c>, <c>#</c>, control character or <c>.</c> or <c>..</c> segment.
	/// </value>
	public string? PathBase { get; set; }

	/// <summary>
	/// Gets the addresses of the proxies that are trusted besides the loopback ones.
	/// </summary>
	/// <value>IPv4 or IPv6 addresses, such as <c>10.0.0.5</c>; empty by default.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append values.")]
	public List<string> KnownProxies { get; } = [];

	/// <summary>
	/// Gets the address ranges of the proxies that are trusted besides the loopback ones.
	/// </summary>
	/// <value>Ranges in CIDR notation, such as <c>10.1.0.0/16</c>; empty by default.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append values.")]
	public List<string> KnownIPNetworks { get; } = [];

	/// <summary>
	/// Gets the host names a forwarded host may name.
	/// </summary>
	/// <value>
	/// Host names, optionally starting with <c>*.</c>; empty by default, which accepts any forwarded host from a trusted
	/// proxy. Naming them is recommended in production.
	/// </value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append values.")]
	public List<string> AllowedHosts { get; } = [];

	/// <summary>
	/// Gets or sets how many proxies in a row are read from a forwarded header.
	/// </summary>
	/// <value>At least 1; 1 by default. With two proxies in a row, set 2 and trust both.</value>
	public int ForwardLimit { get; set; } = 1;

	/// <summary>
	/// Gets or sets whether a proxy on the same machine is trusted.
	/// </summary>
	/// <value><see langword="true"/> by default, as in the framework's own middleware.</value>
	public bool TrustLoopback { get; set; } = true;

	/// <summary>
	/// Checks the values, so that a mistake stops the host while it starts.
	/// </summary>
	/// <param name="sectionPath">The configuration section, for the messages.</param>
	/// <exception cref="InvalidOperationException">A value cannot be used; the message names its key.</exception>
	internal void Validate(string sectionPath = SECTION)
	{
		if (!string.IsNullOrEmpty(PathBase))
		{
			if (PathBase[^1] == '/' || PathBase.Any(static character => char.IsControl(character) || character is '?' or '#') || !IsPathPrefix(PathBase))
			{
				throw new InvalidOperationException(
					$"{sectionPath}:PathBase '{PathBase}' is not a path prefix: it has to start with one '/', not end with it and hold no '?', '#', control character or '.' or '..' segment.");
			}
		}

		foreach (string proxy in KnownProxies)
		{
			if (!IPAddress.TryParse(proxy, out _))
			{
				throw new InvalidOperationException($"{sectionPath}:KnownProxies holds '{proxy}', which is not an IP address.");
			}
		}

		foreach (string network in KnownIPNetworks)
		{
			if (!IPNetwork.TryParse(network, out _))
			{
				throw new InvalidOperationException($"{sectionPath}:KnownIPNetworks holds '{network}', which is not an address range in CIDR notation, such as 10.1.0.0/16.");
			}
		}

		foreach (string host in AllowedHosts)
		{
			string name = host.StartsWith("*.", StringComparison.Ordinal) ? host[2..] : host;

			if (name.Length == 0 || name.Any(char.IsWhiteSpace) || Uri.CheckHostName(name) == UriHostNameType.Unknown)
			{
				throw new InvalidOperationException($"{sectionPath}:AllowedHosts holds '{host}', which is not a host name.");
			}
		}

		if (ForwardLimit < 1)
		{
			throw new InvalidOperationException($"{sectionPath}:ForwardLimit is {ForwardLimit}; it has to be at least 1.");
		}
	}

	/// <summary>
	/// Gets whether a path base can be put in front of the addresses of the application.
	/// </summary>
	/// <param name="pathBase">The path base, decoded.</param>
	/// <returns>
	/// <see langword="true"/> for a path below the root that a browser reads as one of the same origin, without dot
	/// segments: one that starts with <c>//</c> or <c>/\</c>, once or after decoding, names another host.
	/// </returns>
	internal static bool IsPathPrefix(string pathBase)
		=> pathBase.Length > 1 && LocalReturnUrl.IsLocal(pathBase) && !UiSignInEndpoints.HasDotSegment(pathBase);

	/// <summary>
	/// Builds the settings of the framework's forwarded-headers middleware.
	/// </summary>
	/// <returns>
	/// The settings, or <see langword="null"/> when no sender is trusted. The framework's middleware trusts every sender
	/// when both of its lists are empty, so this never returns settings with both empty.
	/// </returns>
	internal ForwardedHeadersOptions? ToForwardedHeadersOptions()
	{
		ForwardedHeadersOptions options = new()
		{
			ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost | ForwardedHeaders.XForwardedPrefix,
			ForwardLimit = ForwardLimit,
		};

		// The framework fills both lists with the loopback addresses, and the configuration decides whether they stay.
		if (!TrustLoopback)
		{
			options.KnownProxies.Clear();
			options.KnownIPNetworks.Clear();
		}

		foreach (string proxy in KnownProxies)
		{
			options.KnownProxies.Add(IPAddress.Parse(proxy));
		}

		foreach (string network in KnownIPNetworks)
		{
			options.KnownIPNetworks.Add(IPNetwork.Parse(network));
		}

		foreach (string host in AllowedHosts)
		{
			options.AllowedHosts.Add(host);
		}

		return options.KnownProxies.Count + options.KnownIPNetworks.Count == 0 ? null : options;
	}
}
