// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// An attribute a server says it implements.
/// </summary>
/// <param name="Name">The attribute name.</param>
/// <param name="IsCompulsory">Whether the server applies it to every key added, asked or not.</param>
/// <remarks>
/// <para>
/// Specification: RFC 4819 section 4.4.
/// </para>
/// </remarks>
public readonly record struct SshPublicKeyAttributeSupport(string Name, bool IsCompulsory);
