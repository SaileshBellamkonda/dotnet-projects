// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Keys;

/// <summary>
/// A restriction or a note that goes with an authorized key. RFC 4819 calls it an attribute.
/// </summary>
/// <param name="Name">The attribute name, for example <c>command-override</c> or <c>from</c>.</param>
/// <param name="Value">The attribute value, possibly empty.</param>
/// <param name="IsCritical">
/// <see langword="true"/> when the key must not be used by a server that does not apply the attribute.
/// </param>
/// <remarks>
/// <para>
/// Specification: RFC 4819 section 4.1.
/// </para>
/// </remarks>
public readonly record struct SshAuthorizedKeyOption(string Name, string Value, bool IsCritical);
