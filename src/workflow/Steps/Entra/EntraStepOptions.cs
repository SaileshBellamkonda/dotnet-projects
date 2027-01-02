// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>What the Entra steps may do. Everything is refused until it is listed.</summary>
public sealed class EntraStepOptions
{
	/// <summary>Gets the domains of the users the steps read and change.</summary>
	/// <value>The part of the user principal name after <c>@</c>, compared as a whole; empty refuses every step.</value>
	public IList<string> AllowedUserDomains { get; } = [];

	/// <summary>Gets or sets whether guests, whose principal names hold <c>#EXT#</c>, are read and changed.</summary>
	/// <value><see langword="false"/> by default. A guest has a principal name in a domain of the tenant but belongs to another organisation.</value>
	public bool AllowGuests { get; set; }

	/// <summary>Gets the groups whose members may change.</summary>
	/// <value>Object ids; empty refuses every change.</value>
	public IList<string> AllowedGroupIds { get; } = [];

	/// <summary>Gets the write steps that may run.</summary>
	/// <value>
	/// Empty by default. The names are <c>CreateUser</c>, <c>UpdateUser</c>, <c>SetAccountEnabled</c>, <c>AddGroupMember</c>,
	/// <c>RemoveGroupMember</c> and <c>RevokeSignInSessions</c>.
	/// </value>
	public IList<string> AllowedWriteOperations { get; } = [];

	/// <summary>Gets the properties that <c>UpdateUser</c>, and <c>CreateUser</c> beside its own, may write.</summary>
	/// <value>Empty by default. Passwords, sign-in names, identities and the account state are refused whatever this list says.</value>
	public IList<string> WritableProperties { get; } = [];

	/// <summary>Gets or sets the most users a search returns.</summary>
	/// <value>From 1 to 999; 100 by default.</value>
	public int MaxResults { get; set; } = 100;
}
