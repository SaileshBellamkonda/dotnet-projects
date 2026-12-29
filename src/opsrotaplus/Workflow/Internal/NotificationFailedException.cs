// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// The failure of a notification provider or contact lookup, in words that hold no contact detail.
/// </summary>
/// <remarks>
/// A step failure is recorded in workflow history and provider error texts can quote an address or a phone number, so
/// this exception never carries the provider's message or exception.
/// </remarks>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "A caller sees it as a step failure and never catches it by type.")]
internal sealed class NotificationFailedException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="NotificationFailedException"/> class.</summary>
	public NotificationFailedException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="NotificationFailedException"/> class.</summary>
	/// <param name="message">The message, which must hold no contact detail.</param>
	public NotificationFailedException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="NotificationFailedException"/> class.</summary>
	/// <param name="message">The message, which must hold no contact detail.</param>
	/// <param name="innerException">The cause, which must hold no contact detail.</param>
	public NotificationFailedException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
