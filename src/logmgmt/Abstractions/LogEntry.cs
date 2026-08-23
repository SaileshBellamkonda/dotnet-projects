// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Represents a structured log entry for centralized application logging with distributed tracing support.
/// </summary>
/// <remarks>
/// <para>
/// This data transfer object maps to the <c>logging.logs</c> database table and follows an immutable,
/// append-only design pattern for audit integrity and high write throughput.
/// </para>
/// <para>
/// The log entry supports distributed tracing via <see cref="TraceId"/> and <see cref="SpanId"/> properties,
/// which follow the W3C Trace Context specification for correlation across microservices.
/// </para>
/// <para>
/// Key characteristics:
/// <list type="bullet">
///   <item>Immutable after creation (sealed record with init-only properties)</item>
///   <item>Optimized for high-throughput writes to centralized logging system</item>
///   <item>Structured properties stored as key-value pairs (maps to HSTORE in PostgreSQL)</item>
///   <item>Time-series indexing on <see cref="Timestamp"/> for efficient queries</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var logEntry = new LogEntry
/// {
///     ApplicationId = Guid.Parse(&quot;a1b2c3d4-e5f6-7890-abcd-ef1234567890&quot;),
///     Timestamp = DateTimeOffset.UtcNow,
///     Level = &quot;Information&quot;,
///     Message = &quot;User authentication successful&quot;,
///     TraceId = &quot;4bf92f3577b34da6a3ce929d0e0e4736&quot;,
///     SpanId = &quot;00f067aa0ba902b7&quot;,
///     Properties = new Dictionary&lt;string, string&gt;
///     {
///         [&quot;UserId&quot;] = &quot;user-123&quot;,
///         [&quot;IpAddress&quot;] = &quot;192.168.1.100&quot;
///     }
/// };
/// </code>
/// </example>
public record class LogEntry
{
	/// <summary>
	/// Gets the unique identifier of the application that generated this log entry.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> that logically references <c>core.applications.id</c> in the database.
	/// </value>
	/// <remarks>
	/// This property establishes a logical foreign key relationship without database-level enforcement
	/// to support cross-schema flexibility and high write performance.
	/// </remarks>
	public required Guid ApplicationId { get; init; }

	/// <summary>
	/// Gets the timestamp when this log entry was created.
	/// </summary>
	/// <value>
	/// A <see cref="DateTimeOffset"/> representing the log entry creation time in UTC.
	/// </value>
	/// <remarks>
	/// This property is indexed in the database for efficient time-series queries and log retention policies.
	/// </remarks>
	public required DateTimeOffset Timestamp { get; init; }

	/// <summary>
	/// Gets the severity level of this log entry.
	/// </summary>
	/// <value>
	/// A string representing the log severity level. Valid values include:
	/// <c>Verbose</c>, <c>Debug</c>, <c>Information</c>, <c>Warning</c>, <c>Error</c>, <c>Fatal</c>.
	/// Maximum length: 31 characters.
	/// </value>
	/// <remarks>
	/// The severity level determines log filtering and alerting behavior in the centralized logging system.
	/// This property is indexed for efficient filtering by severity.
	/// </remarks>
	public required string Level { get; init; }

	/// <summary>
	/// Gets the W3C Trace Context trace identifier for distributed tracing correlation.
	/// </summary>
	/// <value>
	/// A string containing the trace ID in W3C Trace Context format, or <see langword="null"/> if not applicable.
	/// Maximum length: 127 characters.
	/// </value>
	/// <remarks>
	/// <para>
	/// The trace ID uniquely identifies a distributed trace across multiple services and spans.
	/// It follows the W3C Trace Context specification (e.g., <c>4bf92f3577b34da6a3ce929d0e0e4736</c>).
	/// </para>
	/// <para>
	/// This property is indexed with a partial index (non-null values only) for efficient distributed tracing queries.
	/// </para>
	/// </remarks>
	public string? TraceId { get; init; }

	/// <summary>
	/// Gets the W3C Trace Context span identifier for distributed tracing correlation.
	/// </summary>
	/// <value>
	/// A string containing the span ID in W3C Trace Context format, or <see langword="null"/> if not applicable.
	/// Maximum length: 63 characters.
	/// </value>
	/// <remarks>
	/// The span ID uniquely identifies a unit of work within a distributed trace.
	/// It follows the W3C Trace Context specification (e.g., <c>00f067aa0ba902b7</c>).
	/// </remarks>
	public string? SpanId { get; init; }

	/// <summary>
	/// Gets the exception details including stack trace and error message.
	/// </summary>
	/// <value>
	/// A string containing the full exception details, or <see langword="null"/> if no exception occurred.
	/// </value>
	/// <remarks>
	/// This property typically contains the result of <c>Exception.ToString()</c>, which includes
	/// the exception type, message, and full stack trace for debugging purposes.
	/// </remarks>
	public string? Exception { get; init; }

	/// <summary>
	/// Gets the primary log message content.
	/// </summary>
	/// <value>
	/// A string containing the human-readable log message describing the event or operation.
	/// </value>
	/// <remarks>
	/// The message should be concise and descriptive. Additional structured data should be stored
	/// in the <see cref="Properties"/> collection rather than embedded in the message text.
	/// </remarks>
	public required string Message { get; init; }

	/// <summary>
	/// Gets the structured key-value properties for additional log context.
	/// </summary>
	/// <value>
	/// A <see cref="Dictionary{TKey, TValue}"/> of string keys and string values containing
	/// structured log properties. Defaults to an empty dictionary.
	/// </value>
	/// <remarks>
	/// <para>
	/// This property stores additional context as key-value pairs (e.g., user ID, correlation ID, operation name).
	/// In the database, this maps to PostgreSQL's HSTORE data type for efficient storage and indexing.
	/// </para>
	/// <para>
	/// Properties are indexed using a GIN index for fast search and filtering on arbitrary keys.
	/// </para>
	/// </remarks>
	public Dictionary<string, string> Properties { get; } = [];
}
