// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>Names the published steps: the steps a worker resolves by a name prefix, from definitions published while it runs.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md).")]
public static class WorkflowPublishedSteps
{
	/// <summary>The prefix reserved for published steps.</summary>
	/// <value>The constant string value "RestPublished/".</value>
	public const string PREFIX = "RestPublished/";

	/// <summary>The name of the workflow that runs one published operation to test it, as a worker without a service key registers it.</summary>
	/// <value>The constant string value "RestPublished/ConnectorTest".</value>
	/// <remarks>A keyed worker registers it as <c>{serviceKey}/RestPublished/ConnectorTest</c>. A worker that registers it can run published connectors.</remarks>
	public const string TEST_WORKFLOW_NAME = PREFIX + "ConnectorTest";

	/// <summary>The version of <see cref="TEST_WORKFLOW_NAME"/>.</summary>
	/// <value>The constant string value "V1".</value>
	public const string TEST_WORKFLOW_VERSION = "V1";

	/// <summary>Determines whether a step name is a published step name.</summary>
	/// <param name="stepName">The step name.</param>
	/// <returns><see langword="true"/> when the name starts with <see cref="PREFIX"/>, or holds it right after a slash, as the name of a keyed worker's step does (<c>{serviceKey}/RestPublished/...</c>).</returns>
	/// <remarks>The comparison is ordinal. A published step name cannot be registered as an exact step: a worker answers it through a prefix registration.</remarks>
	public static bool IsPublished(string? stepName)
		=> stepName is not null
			&& (stepName.StartsWith(PREFIX, StringComparison.Ordinal) || stepName.Contains("/" + PREFIX, StringComparison.Ordinal));
}
