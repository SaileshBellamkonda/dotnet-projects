// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Client.Features;

/// <summary>
/// The seams of host key checking and authentication that only a client has.
/// </summary>
/// <remarks>
/// <para>
/// Client authentication methods use <see cref="SshFeatureSeams.AUTHENTICATION_METHOD"/>.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshClientFeatureSeams
{
	/// <summary>What decides about unknown host keys, exclusive.</summary>
	public const string UNKNOWN_HOST_KEY_POLICY = "unknown-host-key-policy";

	/// <summary>What receives banners, exclusive.</summary>
	public const string BANNER_HANDLER = "banner-handler";

	/// <summary>What masks the secrets of a command line before it is stored, exclusive.</summary>
	public const string COMMAND_REDACTOR = "command-redactor";

	/// <summary>The settings of host key checking and authentication.</summary>
	public const string AUTHENTICATION_OPTIONS = "client-authentication-options";
}
