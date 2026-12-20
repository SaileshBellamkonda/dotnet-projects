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

	/// <summary>Gets the revision of the YANG library of the device.</summary>
	/// <value>The <c>yang-library-version</c>, or <see langword="null"/> when it was not read.</value>
	public string? YangLibraryVersion { get; init; }

	/// <summary>Gets a value indicating whether a list was cut because the device reports more than is kept.</summary>
	/// <value><see langword="true"/> when something was left out.</value>
	public bool Truncated { get; init; }
}
