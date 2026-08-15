// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// A bounded classification of <em>why</em> a <see cref="FailureDetails"/> happened, independent of
/// <see cref="FailureDetails.IsNonRetriable"/> — that flag is a step author's deliberate retry-policy decision,
/// this is a description of the failure itself, safe to use as a metric tag or span attribute precisely because
/// it is a fixed, small set rather than the unbounded <see cref="FailureDetails.ErrorType"/> string.
/// </summary>
/// <remarks>
/// <see cref="FailureDetails.FromException(Exception)"/> assigns this once, from the failing exception's runtime
/// type, the same way it derives <see cref="FailureDetails.ErrorType"/> — a hand-built <see cref="FailureDetails"/>
/// (a step author's own <c>StepFailureException</c>) may set it explicitly instead.
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FailureCategory
{
	/// <summary>No more specific category applies, or none was determined.</summary>
	/// <remarks>
	/// The default for every pre-existing serialized <c>FAILURE_DETAILS</c> row, and for the unbounded tail of
	/// arbitrary workflow- or step-author exception types <see cref="FailureDetails.FromException(Exception)"/>
	/// cannot otherwise classify — kept as the safe default so classification never has to guess wrong.
	/// </remarks>
	Unknown,

	/// <summary>The operation was cooperatively canceled, not failed by the work itself.</summary>
	/// <remarks>Retrying is meaningless once the token that caused this is already canceled.</remarks>
	Canceled,

	/// <summary>Likely to succeed on retry without any change — a timeout or a network/IO-layer failure.</summary>
	Transient,

	/// <summary>The caller passed bad input, or the environment/configuration is wrong in a way no retry fixes.</summary>
	CallerOrConfig,

	/// <summary>An external system explicitly reported failure, rather than merely being unreachable or slow.</summary>
	/// <remarks>
	/// Distinguished from <see cref="Transient"/> because the dependency actively responded with a rejection — a
	/// different signal for alerting and retry-budget tuning even when both happen to share the same
	/// <see cref="FailureDetails.IsNonRetriable"/> setting.
	/// </remarks>
	Dependency,

	/// <summary>The engine detected a replay/history mismatch — a code or history-integrity bug, not bad input.</summary>
	NonDeterminism,

	/// <summary>Should never have been captured into a <see cref="FailureDetails"/> at all.</summary>
	/// <remarks>
	/// Every real catch site already excludes <see cref="OutOfMemoryException"/>/<see cref="StackOverflowException"/>/
	/// <see cref="AccessViolationException"/> before ever reaching <see cref="FailureDetails.FromException(Exception)"/>,
	/// so this arm is unreachable in practice — included only so the classification switch stays total and
	/// self-documenting rather than silently falling through to <see cref="Unknown"/> for these.
	/// </remarks>
	Fatal,
}
