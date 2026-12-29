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
[SuppressMessage("Design", "CA1033:Interface methods should be callable by child types", Justification = "The role is read through the base interface.")]
public interface ISshServerBuilder : ISshBuilder
{
	/// <inheritdoc/>
	SshBuilderRole ISshFeatureBuilder.Role => SshBuilderRole.Server;
}
