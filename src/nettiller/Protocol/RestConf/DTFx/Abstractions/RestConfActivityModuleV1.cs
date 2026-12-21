// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx;

/// <summary>
/// Represents one YANG module that a device reports in its YANG library.
/// </summary>
/// <param name="Name">The name of the module.</param>
/// <param name="Revision">The revision date of the module, or <see langword="null"/> when the device reports none.</param>
/// <param name="Namespace">The namespace of the module, or <see langword="null"/> when the device reports none.</param>
/// <remarks>
/// <para>
/// Specification: RFC 8525 section 3. The texts are those of the device, scrubbed of the secrets of the credential domain.
/// </para>
/// </remarks>
/// <seealso cref="RestConfGetCapabilitiesActivityResultV1"/>
public sealed record RestConfActivityModuleV1(string Name, string? Revision = null, string? Namespace = null);
