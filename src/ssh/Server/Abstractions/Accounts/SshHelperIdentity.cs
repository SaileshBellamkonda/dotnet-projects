// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>The identity a helper process takes before anything of the application is made in it.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
/// <param name="User">The user id.</param>
/// <param name="Groups">The group ids, the primary one first.</param>
public sealed record SshHelperIdentity(uint User, IReadOnlyList<uint> Groups);
