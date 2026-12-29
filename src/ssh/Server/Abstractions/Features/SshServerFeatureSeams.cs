// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// The seams of authentication, authorization and defence that a server has.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshServerFeatureSeams
{
	/// <summary>Authentication methods of the server, keyed by name.</summary>
	public const string AUTHENTICATION_METHOD = "server-authentication-method";

	/// <summary>What says which methods a user needs, exclusive.</summary>
	public const string AUTHENTICATION_POLICY = "authentication-policy";

	/// <summary>What says which keys may be used, exclusive.</summary>
	public const string PUBLIC_KEY_VERIFIER = "public-key-verifier";

	/// <summary>What checks passwords, exclusive.</summary>
	public const string PASSWORD_VERIFIER = "password-verifier";

	/// <summary>What admits client hosts, exclusive.</summary>
	public const string HOST_BASED_VERIFIER = "host-based-verifier";

	/// <summary>What holds keyboard-interactive conversations, exclusive.</summary>
	public const string INTERACTIVE_AUTHENTICATOR = "interactive-authenticator";

	/// <summary>Authorization policies, keyed.</summary>
	public const string AUTHORIZATION_POLICY = "authorization-policy";

	/// <summary>Address policies, keyed.</summary>
	public const string ADDRESS_POLICY = "address-policy";

	/// <summary>What counts failed attempts, exclusive.</summary>
	public const string ATTEMPT_GUARD = "attempt-guard";

	/// <summary>The settings of authentication.</summary>
	public const string SERVER_OPTIONS = "server-options";

	/// <summary>The settings of defence.</summary>
	public const string DEFENCE_OPTIONS = "defence-options";
}
