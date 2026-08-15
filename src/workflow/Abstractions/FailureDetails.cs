// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Describes an exception that occurred during workflow or step execution, in a form that survives
/// serialization across the storage boundary.
/// </summary>
/// <remarks>
/// Unlike <see cref="WorkflowStatus"/>/<see cref="History.WorkflowEventType"/>, nothing external (no SQL
/// mirror, no cross-service contract) pins these property names — <c>FAILURE_DETAILS</c> persists as opaque
/// <c>TEXT</c>, never parsed by SQL — so they are simply the obvious, maximally generic terms for the concept.
/// </remarks>
public sealed record FailureDetails
{
	/// <summary>Initializes a new instance of the <see cref="FailureDetails"/> class.</summary>
	/// <param name="errorType">The failing exception's fully-qualified type name.</param>
	/// <param name="errorMessage">The failing exception's message.</param>
	/// <param name="stackTrace">The failing exception's stack trace, if available.</param>
	/// <param name="innerFailure">The failure details of the failing exception's inner exception, if any.</param>
	/// <param name="isNonRetriable">Whether this failure should not be retried.</param>
	/// <param name="properties">Additional, provider- or step-specific diagnostic properties.</param>
	/// <param name="category">A bounded classification of why this failure happened, or <see cref="FailureCategory.Unknown"/> if not determined.</param>
	/// <exception cref="ArgumentException"><paramref name="errorType"/> or <paramref name="errorMessage"/> is <see langword="null"/>, empty, or whitespace.</exception>
	[JsonConstructor]
	public FailureDetails(
		string errorType,
		string errorMessage,
		string? stackTrace = null,
		FailureDetails? innerFailure = null,
		bool isNonRetriable = false,
		IReadOnlyDictionary<string, string>? properties = null,
		FailureCategory category = FailureCategory.Unknown)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(errorType);
		ArgumentException.ThrowIfNullOrWhiteSpace(errorMessage);

		ErrorType = errorType;
		ErrorMessage = errorMessage;
		StackTrace = stackTrace;
		InnerFailure = innerFailure;
		IsNonRetriable = isNonRetriable;
		Properties = properties;
		Category = category;
	}

	/// <summary>Initializes a new instance of the <see cref="FailureDetails"/> class, capturing an exception (and, recursively, its inner exceptions).</summary>
	/// <param name="exception">The exception to capture.</param>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <see cref="Category"/> is classified once here, from <paramref name="exception"/>'s own runtime type — never
	/// re-derived per <see cref="InnerFailure"/> level, so a wrapped exception keeps whatever category applied when
	/// <em>it</em> was captured, rather than inheriting its wrapper's.
	/// </remarks>
	public FailureDetails(Exception exception)
		: this(
			(exception ?? throw new ArgumentNullException(nameof(exception))).GetType().FullName ?? exception.GetType().Name,
			exception.Message,
			exception.StackTrace,
			exception.InnerException is Exception inner ? new FailureDetails(inner) : null,
			isNonRetriable: false,
			properties: null,
			category: Classify(exception))
	{
	}

	/// <summary>Gets the failing exception's fully-qualified type name.</summary>
	public string ErrorType { get; }

	/// <summary>Gets the failing exception's message.</summary>
	public string ErrorMessage { get; }

	/// <summary>Gets the failing exception's stack trace, if available.</summary>
	public string? StackTrace { get; }

	/// <summary>Gets the failure details of the failing exception's inner exception, if any.</summary>
	public FailureDetails? InnerFailure { get; }

	/// <summary>Gets whether this failure should not be retried.</summary>
	/// <remarks>
	/// Independent of <see cref="Category"/> by design — this is a step author's own retry-policy decision (set via
	/// a hand-built <see cref="FailureDetails"/> passed to a declared <c>StepFailureException</c>), not something
	/// the engine infers from the failure's category. Two failures in the same <see cref="FailureCategory.Dependency"/>
	/// bucket can legitimately want opposite answers here — an HTTP 422 validation rejection is rarely worth
	/// retrying, a 503 usually is — so category must never override an author's explicit choice.
	/// </remarks>
	public bool IsNonRetriable { get; }

	/// <summary>Gets additional, provider- or step-specific diagnostic properties.</summary>
	public IReadOnlyDictionary<string, string>? Properties { get; }

	/// <summary>Gets a bounded classification of why this failure happened.</summary>
	/// <remarks>
	/// Omitted from the wire when <see cref="FailureCategory.Unknown"/>, the same discipline
	/// <see cref="StackTrace"/>/<see cref="InnerFailure"/> already follow for their own "nothing meaningful to
	/// say" case — every golden and every previously-persisted row was captured before this property existed, so
	/// writing it unconditionally would add a field to all of them and break the frozen wire contract
	/// (<c>WireFormatGoldenTests</c>).
	/// </remarks>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public FailureCategory Category { get; }

	/// <summary>Creates a <see cref="FailureDetails"/> instance capturing <paramref name="exception"/>.</summary>
	/// <param name="exception">The exception to capture.</param>
	/// <returns>A new <see cref="FailureDetails"/> instance.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	public static FailureDetails FromException(Exception exception) => new(exception);

	/// <summary>Classifies an exception's runtime type into a bounded <see cref="FailureCategory"/>.</summary>
	/// <remarks>
	/// Ordered most-specific-first and grounded in the exception types this engine's own step libraries and replay
	/// executor actually produce, not a generic guess. <c>NonDeterministicWorkflowException</c> is matched by its
	/// fully-qualified type name rather than a compile-time <c>catch</c> pattern: it lives in
	/// <c>GoldBull.Workflow.Engine.Exceptions</c>, a project this one (<c>Workflow.Abstractions</c>, deliberately
	/// dependency-free — see this project's own csproj comment) can never reference without creating the circular
	/// project reference <c>Workflow</c> already has back to <c>Workflow.Abstractions</c>.
	/// </remarks>
	private static FailureCategory Classify(Exception exception) => exception switch
	{
		OperationCanceledException => FailureCategory.Canceled,
		OutOfMemoryException or StackOverflowException or AccessViolationException => FailureCategory.Fatal,
		TimeoutException or System.Net.Http.HttpRequestException or System.Net.Sockets.SocketException or IOException => FailureCategory.Transient,
		System.Net.Mail.SmtpException or System.Data.Common.DbException => FailureCategory.Dependency,
		ArgumentException or InvalidOperationException or FormatException or KeyNotFoundException => FailureCategory.CallerOrConfig,
		_ when string.Equals(exception.GetType().FullName, "GoldBull.Workflow.Engine.Exceptions.NonDeterministicWorkflowException", StringComparison.Ordinal) => FailureCategory.NonDeterminism,
		_ => FailureCategory.Unknown,
	};

	/// <summary>Determines whether this failure, or any failure in its <see cref="InnerFailure"/> chain, was caused by an exception of type <typeparamref name="TException"/>.</summary>
	/// <typeparam name="TException">The exception type to look for.</typeparam>
	/// <returns><see langword="true"/> if <typeparamref name="TException"/>'s full name matches this failure's or any ancestor's <see cref="ErrorType"/>; otherwise <see langword="false"/>.</returns>
	/// <remarks>
	/// Deliberately an exact <see cref="ErrorType"/> string match, not a base-type/interface assignability check.
	/// Matching ancestor/interface types too would mean resolving <see cref="ErrorType"/> back to a
	/// <see cref="Type"/> (probing the calling assembly and every loaded assembly as a fallback).
	/// That reflection-heavy resolution has no current consumer in this repo (verified: every call site checks a
	/// single concrete exception type), so the simpler, exact-match design is kept; revisit only if a future
	/// consumer genuinely needs polymorphic exception matching.
	/// </remarks>
	public bool IsCausedBy<TException>() where TException : Exception
	{
		string? targetType = typeof(TException).FullName;
		for (FailureDetails? current = this; current is not null; current = current.InnerFailure)
		{
			if (string.Equals(current.ErrorType, targetType, StringComparison.Ordinal))
			{
				return true;
			}
		}

		return false;
	}
}
