// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>The connection type of the GitHub steps and the settings it has of its own.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class GitHubConnectionType
{
	/// <summary>The value of the <c>Type</c> setting of a GitHub connection.</summary>
	public const string NAME = "github";

	/// <summary>The setting that names the version of the REST API, as a date.</summary>
	public const string API_VERSION = "ApiVersion";
}
