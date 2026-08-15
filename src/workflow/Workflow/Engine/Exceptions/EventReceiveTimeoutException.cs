// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Exceptions;

/// <summary>
/// Thrown by <see cref="WorkflowRunContext.ReceiveEvent{T}"/> when no matching event arrives before its configured
/// timeout.
/// </summary>
/// <remarks>
/// A <see cref="TimeoutException"/>, not a <see cref="OperationCanceledException"/>: the wait ran to its full
/// configured duration and definitively did not receive an event, rather than being cut short by an external
/// <see cref="CancellationToken"/> — <see cref="WorkflowRunContext.ReceiveEvent{T}"/>'s own <c>cancellationToken</c>
/// parameter is what produces the latter.
/// </remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A parameterless overload would produce a timeout with no EventName, which is the whole reason to catch this type over the base TimeoutException.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "See CA1032 suppression above — same reasoning.")]
public sealed class EventReceiveTimeoutException : TimeoutException
{
	/// <summary>Initializes a new instance of the <see cref="EventReceiveTimeoutException"/> class.</summary>
	/// <param name="eventName">The event name that never arrived in time.</param>
	public EventReceiveTimeoutException(string eventName)
		: base($"No '{eventName}' event arrived within the configured timeout.")
	{
		EventName = eventName;
	}

	/// <summary>Gets the event name that never arrived in time.</summary>
	public string EventName { get; }
}
