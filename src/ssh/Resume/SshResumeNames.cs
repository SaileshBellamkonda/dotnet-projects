// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Resume;

/// <summary>
/// The private name of session resume.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 section 6 and RFC 8308 section 2.5.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshResumeNames
{
	/// <summary>The name of the extension and of the channel type of a resumable session.</summary>
	public const string EXTENSION = $"resume@{SshPrivateNames.DOMAIN}";
}
