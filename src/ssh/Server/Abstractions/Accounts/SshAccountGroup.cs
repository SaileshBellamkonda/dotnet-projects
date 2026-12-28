// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>One group of an operating system account.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
/// <param name="Id">The identifier: the group id in decimal digits on Linux, the security identifier on Windows.</param>
/// <param name="Name">The name, or the identifier when the system gives none.</param>
public sealed record SshAccountGroup(string Id, string Name);
