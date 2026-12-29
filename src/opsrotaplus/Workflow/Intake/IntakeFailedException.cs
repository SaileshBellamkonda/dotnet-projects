// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// A delivery was not applied, in words that hold nothing of the delivery or of the failure.
/// </summary>
/// <remarks>
/// A step failure is recorded in workflow history and the workflow reads the type of it, so the message holds only the hook
/// name, counts and type names.
/// </remarks>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "A caller sees it as a step failure and reads its type name.")]
internal sealed class IntakeFailedException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="IntakeFailedException"/> class.</summary>
	public IntakeFailedException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="IntakeFailedException"/> class.</summary>
	/// <param name="message">The message.</param>
	public IntakeFailedException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="IntakeFailedException"/> class.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause, which must hold nothing of the delivery.</param>
	public IntakeFailedException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
