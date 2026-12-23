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
/// With no rule, the policy allows nothing. It does not refuse a login then, which the server stops on a denial alone:
/// see <see cref="SshAccessPolicy"/>. The rules are settable, so that configuration can bind them.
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
