// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.ThirdPartyExtension;

/// <summary>
/// The names of what the sample adds. Private names take the form <c>name@domain</c>.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 section 6.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class SampleNames
{
	/// <summary>The owner of the sample's feature records: the full name of this assembly.</summary>
	public const string OWNER = "GoldBull.Ssh.ThirdPartyExtension";

	/// <summary>The name of the sample cipher.</summary>
	public const string CIPHER = "aes256-gcm-sample@example.com";

	/// <summary>The name of the sample subsystem.</summary>
	public const string SUBSYSTEM = "echo@example.com";

	/// <summary>The name of the sample forwarding protocol.</summary>
	public const string FORWARDING_PROTOCOL = "sample-tcp@example.com";

	/// <summary>The name the sample audit sink is added under.</summary>
	public const string AUDIT_SINK = "sample-audit";

	/// <summary>The name the sample middleware is added under.</summary>
	public const string COMMAND_MIDDLEWARE = "sample-command-check";

	/// <summary>The contract version of the libraries that the sample was built for.</summary>
	internal const int BUILT_FOR_CONTRACT = 1;
}
