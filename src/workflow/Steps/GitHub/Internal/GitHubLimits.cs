// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>Bounds of what the GitHub steps take from an answer.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class GitHubLimits
{
	/// <summary>The longest text of an answer that a result or a failure holds unless a member allows more, in UTF-16 characters.</summary>
	public const int MAX_TEXT_LENGTH = 256;

	/// <summary>The longest address of an answer that a result holds, in UTF-16 characters.</summary>
	public const int MAX_URL_LENGTH = 2048;

	/// <summary>The longest title that a result holds, in UTF-16 characters.</summary>
	public const int MAX_TITLE_LENGTH = 1024;

	/// <summary>The longest text of an issue that a result holds, in UTF-16 characters, which is the most GitHub takes.</summary>
	public const int MAX_BODY_LENGTH = 65_536;

	/// <summary>The largest file that a step reads or writes, in bytes, which is the most GitHub gives as content of an answer.</summary>
	public const int MAX_FILE_BYTES = 1024 * 1024;

	/// <summary>The most labels that a result holds.</summary>
	public const int MAX_LABELS = 100;

	/// <summary>The most items of one page, which is the most that GitHub gives.</summary>
	public const int PAGE_SIZE = 100;

	/// <summary>The most pages that one list is read from.</summary>
	public const int MAX_PAGES = 3;

	/// <summary>The most items that one list holds.</summary>
	public const int MAX_ITEMS = PAGE_SIZE * MAX_PAGES;
}
