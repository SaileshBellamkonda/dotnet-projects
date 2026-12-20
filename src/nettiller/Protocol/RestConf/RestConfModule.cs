// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// A YANG module that a device implements or imports.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8525 section 3.</para>
/// </remarks>
public sealed record RestConfModule
{
	/// <summary>Gets the name of the module.</summary>
	/// <value>The module name.</value>
	public required string Name { get; init; }

	/// <summary>Gets the revision of the module.</summary>
	/// <value>The revision date, or <see langword="null"/> when the module has none.</value>
	public string? Revision { get; init; }

	/// <summary>Gets the XML namespace of the module.</summary>
	/// <value>The namespace, or <see langword="null"/> when the device reports none.</value>
	public string? Namespace { get; init; }
}
