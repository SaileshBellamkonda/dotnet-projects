// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// A firing alert of a delivery has no assignment group, or none that exists.
/// </summary>
/// <remarks>
/// A step failure is recorded in workflow history and the workflow reads the type of it, so the message holds only the hook
/// name, counts and type names.
/// </remarks>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "A caller sees it as a step failure and reads its type name.")]
internal sealed class IntakeUnroutableException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="IntakeUnroutableException"/> class.</summary>
	public IntakeUnroutableException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="IntakeUnroutableException"/> class.</summary>
	/// <param name="message">The message.</param>
	public IntakeUnroutableException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="IntakeUnroutableException"/> class.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause, which must hold nothing of the delivery.</param>
	public IntakeUnroutableException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
