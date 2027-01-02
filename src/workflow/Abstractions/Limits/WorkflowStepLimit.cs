// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Limits;

/// <summary>
/// The named limit a step runs under, and the key it is counted by.
/// </summary>
/// <param name="Name">The name of a limit of the task hub, at most <see cref="WorkflowLimitConstants.MAX_LIMIT_NAME_LENGTH"/> long.</param>
/// <param name="Key">
/// What the limit is counted by, so that each key has its own room and rate, or <see langword="null"/> to count every step
/// of the name together. At most <see cref="WorkflowLimitConstants.MAX_LIMIT_KEY_LENGTH"/> long. It is stored and shown
/// in clear text, also when payload encryption is on, so it must hold no personal data or secret.
/// </param>
/// <remarks>A step names one limit at most.</remarks>
public sealed record WorkflowStepLimit(string Name, string? Key = null)
{
	/// <summary>Refuses a limit that a store cannot keep.</summary>
	/// <exception cref="ArgumentException">
	/// <see cref="Name"/> is blank or too long, or <see cref="Key"/> is set and blank or too long.
	/// </exception>
	public void Validate()
	{
		WorkflowLimitConstants.ValidateLimitName(Name, nameof(Name));
		if (Key is not null)
		{
			WorkflowLimitConstants.ValidateLimitKey(Key, nameof(Key));
		}
	}
}
