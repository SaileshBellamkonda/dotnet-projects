// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>Keys of <see cref="FailureDetails.Properties"/> that steps set and workflows read.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class WorkflowFailureProperties
{
	/// <summary>
	/// The number of seconds a service asked to wait before the next call, as a whole number in the invariant culture. A
	/// step that was refused for its rate sets it, so that a workflow can wait on a timer.
	/// </summary>
	public const string RETRY_AFTER_SECONDS = "retryAfterSeconds";
}
