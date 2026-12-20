// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// What a device says it supports over RESTCONF.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 sections 3.3.3 and 9, and RFC 8525 section 3.</para>
/// </remarks>
public sealed record RestConfCapabilities
{
	/// <summary>Gets the capability URIs of the server.</summary>
	/// <value>Empty when the device lists none.</value>
	public IReadOnlyList<string> Capabilities { get; init; } = [];

	/// <summary>Gets the YANG modules of the device.</summary>
	/// <value>Empty when the device has no YANG library.</value>
	public IReadOnlyList<RestConfModule> Modules { get; init; } = [];

	/// <summary>Gets the datastores that the YANG library lists (RFC 8525).</summary>
	/// <value>Identities with their module name, such as <c>ietf-datastores:operational</c>; empty when the library lists none.</value>
	public IReadOnlyList<string> Datastores { get; init; } = [];

	/// <summary>Gets the revision of the YANG library of the device.</summary>
	/// <value>The <c>yang-library-version</c>, or <see langword="null"/> when it was not read.</value>
	public string? YangLibraryVersion { get; init; }

	/// <summary>Gets a value indicating whether a list was cut because the device reports more than is kept.</summary>
	/// <value><see langword="true"/> when something was left out.</value>
	public bool Truncated { get; init; }

	/// <summary>Gets a value indicating whether the server supports the <c>depth</c> query parameter.</summary>
	/// <value><see langword="true"/> when the capability is listed.</value>
	public bool SupportsDepth => Has(PREFIX + "depth:1.0");

	/// <summary>Gets a value indicating whether the server supports the <c>fields</c> query parameter.</summary>
	/// <value><see langword="true"/> when the capability is listed.</value>
	public bool SupportsFields => Has(PREFIX + "fields:1.0");

	/// <summary>Gets a value indicating whether the server supports YANG Patch (RFC 8072).</summary>
	/// <value><see langword="true"/> when the capability is listed.</value>
	public bool SupportsYangPatch => Has(PREFIX + "yang-patch:1.0");

	/// <summary>Gets a value indicating whether the server has the datastores of RFC 8527.</summary>
	/// <value><see langword="true"/> when the library lists the operational datastore.</value>
	public bool SupportsNmda => Datastores.Contains("ietf-datastores:operational", StringComparer.Ordinal);

	/// <summary>Tells whether the server lists a capability.</summary>
	/// <param name="feature">The capability URI, without its query part.</param>
	/// <returns><see langword="true"/> when the URI is listed, with or without a query part.</returns>
	public bool Has(string feature)
	{
		ArgumentException.ThrowIfNullOrEmpty(feature);
		return Capabilities.Any(uri => uri.StartsWith(feature, StringComparison.Ordinal) && (uri.Length == feature.Length || uri[feature.Length] == '?'));
	}

	private const string PREFIX = "urn:ietf:params:restconf:capability:";
}
