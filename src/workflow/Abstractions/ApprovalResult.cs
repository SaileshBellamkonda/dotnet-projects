// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// The outcome of an approval: what was decided and, where one was given, why.
/// </summary>
public sealed record ApprovalResult
{
	/// <summary>Initializes a new instance of the <see cref="ApprovalResult"/> class.</summary>
	/// <param name="decision">What was decided.</param>
	/// <param name="reason">Why. Required for <see cref="ApprovalDecision.Deny"/>, optional otherwise.</param>
	/// <exception cref="ArgumentException"><paramref name="decision"/> is <see cref="ApprovalDecision.Deny"/> and <paramref name="reason"/> is <see langword="null"/>, empty, or white space.</exception>
	public ApprovalResult(ApprovalDecision decision, string? reason = null)
	{
		if (decision == ApprovalDecision.Deny)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(reason);
		}

		Decision = decision;
		Reason = reason;
	}

	/// <summary>Gets what was decided.</summary>
	public ApprovalDecision Decision { get; }

	/// <summary>Gets why, or <see langword="null"/> if no reason was given.</summary>
	/// <remarks>Recorded in the instance's history, which anyone allowed to read the instance can see: put no secret in it.</remarks>
	public string? Reason { get; }
}
