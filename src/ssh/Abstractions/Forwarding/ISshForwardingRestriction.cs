// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Forwarding;

/// <summary>
/// A forwarding policy that only ever refuses. It takes away from what other policies allow and grants nothing.
/// </summary>
/// <remarks>
/// <para>
/// While every registered policy is one of these, a server refuses a forwarding without asking them and without looking
/// up the name of its target. A <see cref="SshForwardingDecision.Allow"/> from such a policy counts as
/// <see cref="SshForwardingDecision.Abstain"/>.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshForwardingRestriction : ISshForwardingPolicy;
