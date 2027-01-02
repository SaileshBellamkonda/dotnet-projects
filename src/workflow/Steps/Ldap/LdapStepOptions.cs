// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>What the LDAP steps may do. Everything is refused until it is listed.</summary>
public sealed class LdapStepOptions
{
	/// <summary>Gets the trees the steps work in.</summary>
	/// <value>Distinguished names; empty refuses every step.</value>
	public IList<string> AllowedBaseDns { get; } = [];

	/// <summary>Gets the groups whose members may change.</summary>
	/// <value>Distinguished names, which must also lie in an allowed tree; empty refuses every change.</value>
	public IList<string> AllowedGroupDns { get; } = [];

	/// <summary>Gets or sets the attributes that may be returned and named in a filter.</summary>
	/// <value><see langword="null"/>, the default, allows the name, mail and account name attributes; an empty list allows none.</value>
	[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Unset and empty mean different things.")]
	public IList<string>? ReadableAttributes { get; set; }

	/// <summary>Gets the attributes that <c>CreateEntry</c> and <c>SetAttributes</c> may write.</summary>
	/// <value>Empty by default. Membership, account control, password and delegation attributes are refused whatever this list says.</value>
	public IList<string> WritableAttributes { get; } = [];

	/// <summary>Gets the object classes that <c>CreateEntry</c> may give a new entry.</summary>
	/// <value>Every class of a request must be listed, the superior ones it names included; empty, the default, refuses every new entry.</value>
	public IList<string> AllowedObjectClasses { get; } = [];

	/// <summary>Gets or sets whether <c>AddGroupMember</c> may add a group to a group.</summary>
	/// <value><see langword="false"/> by default: the members of an added group get what the group gives.</value>
	public bool AllowNestedGroups { get; set; }

	/// <summary>Gets the write steps that may run.</summary>
	/// <value>
	/// Empty by default. The names are <c>CreateEntry</c>, <c>SetAttributes</c>, <c>AddGroupMember</c>, <c>RemoveGroupMember</c>,
	/// <c>EnableUser</c>, <c>DisableUser</c> and <c>Move</c>.
	/// </value>
	public IList<string> AllowedWriteOperations { get; } = [];

	/// <summary>Gets or sets the most entries a search returns.</summary>
	/// <value>From 1 to 1000; 100 by default.</value>
	public int MaxResults { get; set; } = 100;

	/// <summary>Gets or sets whether a connection may send its password without TLS.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowPlaintext { get; set; }

	/// <summary>Gets or sets a folder of certificate authorities to trust instead of those of the system.</summary>
	/// <value>An absolute path, or <see langword="null"/>. Linux and macOS only.</value>
	public string? TrustedCertificateDirectory { get; set; }

	/// <summary>Gets or sets how long one call to the server may take.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
}
