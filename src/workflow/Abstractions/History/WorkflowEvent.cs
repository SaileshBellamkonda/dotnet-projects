// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// The abstract base of every event recorded in a workflow instance's replayable history.
/// </summary>
/// <remarks>
/// Concrete subtypes use a public parameterless constructor with settable/init properties rather than a
/// positional constructor, so
/// the polymorphic wire converter can construct any concrete type uniformly by property name, with no
/// per-type constructor-overload resolution.
/// </remarks>
public abstract class WorkflowEvent
{
	/// <summary>Initializes a new instance of the <see cref="WorkflowEvent"/> class, stamping <see cref="Timestamp"/> to the current UTC time.</summary>
	protected WorkflowEvent() => Timestamp = DateTime.UtcNow;

	/// <summary>Gets the discriminator identifying this event's concrete kind.</summary>
	/// <value>A <see cref="History.WorkflowEventType"/> value, overridden by every concrete subtype to return its own kind.</value>
	public abstract WorkflowEventType EventType { get; }

	/// <summary>Gets the event's position within its workflow instance's history.</summary>
	/// <value>A monotonically increasing identifier, unique within one execution's history.</value>
	public required int EventId { get; init; }

	/// <summary>Gets or sets whether this event has already been processed during a prior replay pass.</summary>
	/// <value><see langword="true"/> once the replay executor has visited this event; otherwise <see langword="false"/>.</value>
	public bool IsPlayed { get; set; }

	/// <summary>Gets or sets the UTC instant this event was recorded.</summary>
	/// <value>Defaults to the UTC time at construction; deserialization overwrites it with the persisted value.</value>
	public DateTime Timestamp { get; set; }
}
