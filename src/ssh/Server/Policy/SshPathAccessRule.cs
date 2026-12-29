// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// A rule about a folder of a file service and everything under it.
/// </summary>
/// <remarks>
/// <para>
/// It is compared with the path that is then used, with <c>..</c> and links resolved, by whole segments, so
/// <c>/srv/data</c> does not cover <c>/srv/data-other</c>.
/// </para>
/// <para>
/// A rule that denies or requires approval ignores, on every platform, the case of names and dots and spaces at their
/// end, since a file system that reads two such names as one can be served from any of them. Where the file system keeps
/// them apart, the rule therefore also covers folders that differ from <see cref="Folder"/> in those alone. A rule that
/// allows covers names as the platform compares them: on Windows without case, and elsewhere as written.
/// </para>
/// <para>
/// A policy cannot know which folder an 8.3 short name, such as <c>SECRET~1</c>, stands for. The SFTP server on Windows
/// asks about the long names. A name of that form that reaches the policy is therefore taken, by a rule that denies or
/// requires approval, to be any name of the rule at its place, so such a rule also covers files and folders that really
/// are called so. A short name that was set by hand to another form is not recognized, so where the file system is not
/// resolved by the server, allow only what is wanted. Composed and decomposed forms of a letter are not taken as one.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshPathAccessRule
{
	/// <summary>Gets or sets what the rule does.</summary>
	/// <value><see cref="SshAccessRuleEffect.Deny"/> by default.</value>
	public SshAccessRuleEffect Effect { get; set; }

	/// <summary>Gets or sets the folder, or the file, in the name space of the file service.</summary>
	/// <value>
	/// An absolute path with <c>/</c> separators and without <c>.</c> or <c>..</c>. A server does not start with an empty
	/// or another one.
	/// </value>
	public string Folder { get; set; } = string.Empty;

	/// <summary>Gets the operations the rule is for.</summary>
	/// <value>Empty, the default, for every operation.</value>
	public IList<SshPathOperation> Operations { get; } = [];

	/// <summary>Gets or sets the user the rule is for.</summary>
	/// <value><see langword="null"/>, the default, for every user.</value>
	public string? UserName { get; set; }
}
