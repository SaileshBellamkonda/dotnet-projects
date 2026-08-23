// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using WireLogEntry = GoldBull.Core.Logging.LogEntry;

namespace GoldBull.LogMgmt;

/// <summary>
/// Serilog batching sink that streams log events to a gRPC logging service.
/// </summary>
/// <remarks>
/// Aggregates log events and transmits them via client streaming RPC with lazy client initialization.
/// </remarks>
internal sealed class GrpcLogClientBatchingSink : IBatchedLogEventSink
{
	/// <summary>The time one batch may take, so that a server that stops answering does not hold the sink forever.</summary>
	private static readonly TimeSpan _defaultBatchTimeout = TimeSpan.FromSeconds(30);

	/// <summary>The time each batch call may take.</summary>
	private readonly TimeSpan _batchTimeout;
	/// <summary>The unique identifier for the application included in each log entry transmitted to the gRPC service.</summary>
	private readonly string _applicationId;
	/// <summary>The lazy gRPC log client used for streaming log entries to the remote logging service.</summary>
	private readonly LazyGrpcLogClient _grpcLogClient;

	/// <summary>
	/// Initializes a new instance of the <see cref="GrpcLogClientBatchingSink"/> class.
	/// </summary>
	/// <param name="grpcLogClient">The lazy gRPC log client for streaming log entries.</param>
	/// <param name="applicationId">The unique identifier for the application generating logs.</param>
	/// <param name="batchTimeout">The time one batch call may take, or <see langword="null"/> for 30 seconds.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="grpcLogClient"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="applicationId"/> is <see langword="null"/>, empty, or whitespace.</exception>
	public GrpcLogClientBatchingSink(LazyGrpcLogClient grpcLogClient, string applicationId, TimeSpan? batchTimeout = null)
	{
		ArgumentNullException.ThrowIfNull(grpcLogClient);
		ArgumentException.ThrowIfNullOrWhiteSpace(applicationId);

		_applicationId = applicationId;
		_grpcLogClient = grpcLogClient;
		_batchTimeout = batchTimeout ?? _defaultBatchTimeout;
	}

	/// <summary>
	/// Emits a batch of log events to the gRPC logging service.
	/// </summary>
	/// <param name="batch">The log events to transmit.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="batch"/> is <see langword="null"/>.</exception>
	/// <exception cref="RpcException">Thrown when the gRPC call fails due to network issues, service unavailability, protocol errors, or because it did not finish before its deadline.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous. The method does not accept a cancellation token parameter.
	/// </para>
	/// <para>
	/// Converts Serilog log events to gRPC protocol buffer format and streams them to the remote logging service
	/// using client streaming RPC. Returns immediately if the batch is empty. The call carries a deadline.
	/// </para>
	/// <para>
	/// The message is rendered with the invariant culture. A property that holds text or a character is sent as it is, without the
	/// quotes of the Serilog literal form; every other property is sent as Serilog renders it with the invariant culture.
	/// </para>
	/// </remarks>
	public async Task EmitBatchAsync(IReadOnlyCollection<LogEvent> batch)
	{
		ArgumentNullException.ThrowIfNull(batch);
		if (batch.Count == 0)
		{
			return;
		}

		using AsyncClientStreamingCall<WireLogEntry, Empty> streamRequest = _grpcLogClient.LogClient.Value.Stream(deadline: DateTime.UtcNow.Add(_batchTimeout));
		foreach (LogEvent logEvent in batch)
		{
			WireLogEntry logEntry = new()
			{
				ApplicationId = _applicationId,
				Timestamp = logEvent.Timestamp.ToTimestamp(),
				Level = logEvent.Level.ToLogLevel(),
				TraceId = logEvent.TraceId?.ToString(),
				SpanId = logEvent.SpanId?.ToString(),
				Exception = logEvent.Exception?.ToString(),
				Message = logEvent.RenderMessage(CultureInfo.InvariantCulture)
			};
			foreach (KeyValuePair<string, LogEventPropertyValue> property in logEvent.Properties)
			{
				logEntry.Properties.Add(property.Key, ToPropertyText(property.Value));
			}

			await streamRequest.RequestStream.WriteAsync(logEntry).ConfigureAwait(false);
		}

		await streamRequest.RequestStream.CompleteAsync().ConfigureAwait(false);
		_ = await streamRequest.ResponseAsync.ConfigureAwait(false);
	}

	/// <summary>
	/// Turns a property value into the text the log store keeps.
	/// </summary>
	/// <param name="value">The property value.</param>
	/// <returns>The text of a text or character value as it is; otherwise the value as Serilog renders it with the invariant culture.</returns>
	private static string ToPropertyText(LogEventPropertyValue value) => value switch
	{
		ScalarValue { Value: string text } => text,
		ScalarValue { Value: char character } => character.ToString(),
		_ => value.ToString(null, CultureInfo.InvariantCulture),
	};

	/// <summary>
	/// Handles empty batch scenarios by returning a completed task.
	/// </summary>
	/// <returns>A completed <see cref="Task"/>.</returns>
	public Task OnEmptyBatchAsync() => Task.CompletedTask;
}
