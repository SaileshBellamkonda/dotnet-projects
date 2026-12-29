// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>The versions of the REST API that the requests name, each in <c>api-version</c>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class AzureDevOpsApiVersions
{
	/// <summary>The version of every request that needs no preview.</summary>
	public const string REST = "7.1";

	/// <summary>The version of the comments of work items, which are in preview.</summary>
	public const string COMMENTS = "7.1-preview.4";

	/// <summary>The version of the data of a connection, which is in preview.</summary>
	public const string CONNECTION_DATA = "7.1-preview";
}
