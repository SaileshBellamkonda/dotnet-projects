// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// The rules of the access policy.
/// </summary>
/// <remarks>
/// <para>
/// With no rule, nothing is allowed, logging in included. It is settable, so that configuration can bind it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshAccessPolicyOptions
{
	/// <summary>Gets the rules about logging in, shells, commands and subsystems.</summary>
	/// <value>Empty at first.</value>
	public IList<SshSessionAccessRule> Sessions { get; } = [];

	/// <summary>Gets the rules about forwarding.</summary>
	/// <value>Empty at first.</value>
	public IList<SshForwardingAccessRule> Forwarding { get; } = [];

	/// <summary>Gets the rules about paths of a file service.</summary>
	/// <value>Empty at first.</value>
	public IList<SshPathAccessRule> Paths { get; } = [];
}
