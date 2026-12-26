// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>Says whether an account that proved who it is may log in.</summary>
/// <remarks>
/// <para>
/// It gives each connection an <see cref="ISshAccountLogin"/>, which checks its passwords and is asked before a login is
/// reported as successful. An implementation is safe to call from several threads at once.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public interface ISshAccountPolicy
{
	/// <summary>Begins the login of one connection.</summary>
	/// <returns>The login, which the connection disposes of when it ends.</returns>
	ISshAccountLogin BeginLogin();
}
