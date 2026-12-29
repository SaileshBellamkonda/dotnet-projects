// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>Bounds of what the Jira steps take from an answer.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class JiraLimits
{
	/// <summary>The longest text of an answer that a result or a failure holds unless a member allows more, in UTF-16 characters.</summary>
	public const int MAX_TEXT_LENGTH = 256;

	/// <summary>The longest description that a result holds, in UTF-16 characters; Jira takes no longer one.</summary>
	public const int MAX_BODY_LENGTH = 32_767;

	/// <summary>The most items that one list of a result holds.</summary>
	public const int MAX_ITEMS = 100;

	/// <summary>The longest token of a next page that a result holds; one is never cut.</summary>
	public const int MAX_TOKEN_LENGTH = 4096;
}
