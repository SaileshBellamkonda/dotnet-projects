// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// What the names that only these libraries use have in common.
/// </summary>
/// <remarks>
/// <para>
/// A name that is not registered has the form <c>name@domain</c>, with a domain its owner controls. Every such name of
/// these libraries is built from <see cref="DOMAIN"/>.
/// </para>
/// <para>
/// Specification: RFC 4251 section 6.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshPrivateNames
{
	/// <summary>The domain of the private names.</summary>
	public const string DOMAIN = "gold-bull.in";
}
