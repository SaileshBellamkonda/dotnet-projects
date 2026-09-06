// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The optional forms of the commit command that a platform accepts.
/// </summary>
[Flags]
public enum CommitFeatures
{
	/// <summary>The commit command takes no options.</summary>
	None = 0,

	/// <summary>The commit can carry a comment; <see cref="CommitSpec.CommentTemplate"/> shows how.</summary>
	Comment = 1,

	/// <summary>The commit can be a trial that the device rolls back unless it is confirmed; <see cref="CommitSpec.ConfirmedTemplate"/> and <see cref="CommitSpec.ConfirmUnit"/> show how.</summary>
	Confirmed = 2,

	/// <summary>The candidate can be validated without applying it; <see cref="CommitSpec.CheckCommand"/> is the command.</summary>
	Check = 4,
}
