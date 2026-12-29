// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx;

/// <summary>
/// One device of an inventory source, as far as an orchestration needs to know it: by what name to ask for it, and which
/// credential domain has to do the asking.
/// </summary>
/// <param name="Name">The name of the device in the inventory source.</param>
/// <param name="CredentialDomain">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
public sealed record ComplianceDeviceV1(string Name, string? CredentialDomain = null);
