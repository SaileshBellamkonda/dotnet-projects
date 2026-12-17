// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;

namespace GoldBull.Architecture;

/// <summary>
/// One rule of the committed-content boundary that <see cref="CommittedReferenceRules"/> enforces.
/// </summary>
internal enum CommittedReferenceRule
{
	/// <summary>
	/// Rule 1: the text names a git-ignored local path (local plans, local memory, worktrees, test results, status notes).
	/// </summary>
	IgnoredLocalPath = 1,

	/// <summary>
	/// Rule 2: the text names a path outside the repository (an absolute or home-directory path, or a sibling clone).
	/// </summary>
	OutOfRepoPath = 2,

	/// <summary>
	/// Rule 3: the text names a path of the pre-product-first layout, which no longer exists.
	/// </summary>
	DanglingLayoutPath = 3,

	/// <summary>
	/// Rule 4: the text cites an identifier of a local plan (decision, ledger, mandate, milestone, work-package, phase,
	/// task, plan-folder, group-key or group-folder id).
	/// </summary>
	PlanIdentifier = 4,

	/// <summary>
	/// Rule 5: a relative Markdown link whose target is neither a tracked file nor a directory holding tracked files, or
	/// whose <c>#anchor</c> names no heading of the target page.
	/// </summary>
	BrokenMarkdownLink = 5,

	/// <summary>
	/// Rule 6: the text names a documentation page (a <c>docs/</c> path ending in <c>.md</c>, an own-repository URL of one
	/// included) that is not a tracked file.
	/// </summary>
	DanglingDocPath = 6,
}
