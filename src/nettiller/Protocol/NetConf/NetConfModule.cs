// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>A data model module that a capability URI names.</summary>
/// <remarks>Specification: RFC 6241 section 8.1 (a capability URI may carry parameters).</remarks>
/// <param name="Name">The <c>module</c> parameter.</param>
/// <param name="Namespace">The URI before its parameters.</param>
/// <param name="Revision">The <c>revision</c> parameter, or <see langword="null"/>.</param>
public sealed record NetConfModule(string Name, string Namespace, string? Revision);
