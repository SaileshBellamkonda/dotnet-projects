// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Represents a failed CsCheck property.
/// </summary>
/// <param name="Test">The class and method of the test, or its reported name when the report does not give them.</param>
/// <param name="Seed">The seed of the failure, or <see langword="null"/> when none can be read.</param>
/// <param name="Replay">The commands that replay the failure, or <see langword="null"/> when replay is unavailable.</param>
/// <param name="Detail">What to know about the replay, or why there is none.</param>
public sealed record CsCheckFailure(string Test, string? Seed, ReplayCommand? Replay, string Detail)
{
	/// <summary>
	/// Gets what stands behind the result.
	/// </summary>
	/// <value>Always <see cref="VerifyEvidence.Tested"/>, because a test ran and failed.</value>
	[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Every result carries its label in the JSON form.")]
	public VerifyEvidence Evidence => VerifyEvidence.Tested;
}
