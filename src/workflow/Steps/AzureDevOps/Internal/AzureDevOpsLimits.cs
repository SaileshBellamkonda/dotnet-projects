// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>Bounds of what the Azure DevOps steps take from an answer.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class AzureDevOpsLimits
{
	/// <summary>The longest text of an answer that a result or a failure holds unless a member allows more, in UTF-16 characters.</summary>
	public const int MAX_TEXT_LENGTH = 256;

	/// <summary>The longest address of an answer that a result holds, in UTF-16 characters.</summary>
	public const int MAX_URL_LENGTH = 2048;

	/// <summary>The longest title that a result holds, in UTF-16 characters.</summary>
	public const int MAX_TITLE_LENGTH = 1024;

	/// <summary>The longest text of a work item that a result holds, in UTF-16 characters.</summary>
	public const int MAX_DESCRIPTION_LENGTH = 65_536;

	/// <summary>The largest file that a step reads or writes, in bytes.</summary>
	public const int MAX_FILE_BYTES = 1024 * 1024;

	/// <summary>The most tags that a result holds.</summary>
	public const int MAX_TAGS = 100;

	/// <summary>The longest tag, in UTF-16 characters, which is the most that Azure DevOps takes.</summary>
	public const int MAX_TAG_LENGTH = 400;

	/// <summary>The most work items that the search for an idempotency key looks at.</summary>
	public const int MAX_SEARCHED_ITEMS = 20;

	/// <summary>The comments asked for in one page.</summary>
	public const int COMMENT_PAGE_SIZE = 200;

	/// <summary>The most pages that one list is read from.</summary>
	public const int MAX_PAGES = 3;

	/// <summary>The most items that one list holds.</summary>
	public const int MAX_ITEMS = 300;
}
