// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// A hook has no source settings, or wrong ones.
/// </summary>
/// <remarks>
/// A step failure is recorded in workflow history and the workflow reads the type of it, so the message holds only the hook
/// name, counts and type names.
/// </remarks>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "A caller sees it as a step failure and reads its type name.")]
internal sealed class IntakeUnconfiguredException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="IntakeUnconfiguredException"/> class.</summary>
	public IntakeUnconfiguredException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="IntakeUnconfiguredException"/> class.</summary>
	/// <param name="message">The message.</param>
	public IntakeUnconfiguredException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="IntakeUnconfiguredException"/> class.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause, which must hold nothing of the delivery.</param>
	public IntakeUnconfiguredException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
