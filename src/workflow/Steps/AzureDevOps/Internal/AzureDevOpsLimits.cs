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

	/// <summary>The most pages that one list is read from.</summary>
	public const int MAX_PAGES = 3;

	/// <summary>The most items that one list holds.</summary>
	public const int MAX_ITEMS = 300;
}
