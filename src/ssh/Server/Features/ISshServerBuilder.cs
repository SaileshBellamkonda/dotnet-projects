// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Features;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// The builder of one server.
/// </summary>
/// <remarks>
/// <para>
/// The verbs that every role has apply to it too, the forwarding policies among them.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1040:Avoid empty interfaces", Justification = "A builder that verbs of any package extend.")]
public interface ISshServerBuilder : ISshBuilder;
