// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// The seams of path policy, approval and the terminal handler.
/// </summary>
/// <remarks>
/// <para>
/// Forwarding policies use <see cref="SshFeatureSeams.FORWARDING_POLICY"/>.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshServerPolicyFeatureSeams
{
	/// <summary>Path policies, keyed.</summary>
	public const string PATH_POLICY = "path-policy";

	/// <summary>What approves held requests, exclusive.</summary>
	public const string APPROVER = "approver";

	/// <summary>What masks the secrets of a command line before it is stored, exclusive.</summary>
	public const string COMMAND_REDACTOR = "command-redactor";

	/// <summary>What records the use of keys, exclusive.</summary>
	public const string KEY_USE_RECORDER = "key-use-recorder";

	/// <summary>The built-in terminal handler and its settings.</summary>
	public const string TERMINAL = "terminal";
}
