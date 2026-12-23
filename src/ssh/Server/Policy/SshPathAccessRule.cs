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
/// <c>/srv/data</c> does not cover <c>/srv/data-other</c>. Names are compared as the file system compares them: on
/// Windows without case, and however a name is written, short names included.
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
