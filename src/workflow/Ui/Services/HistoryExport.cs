// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;

namespace GoldBull.Workflow.Ui.Services;

/// <summary>
/// Writes the whole history of one execution as a JSON document, every event as it was stored.
/// </summary>
/// <remarks>
/// <para>
/// The screens read the history as a summary; an export reads it again in full, a page at a time, so that no payload is
/// left out or cut short. It uses the route the screens read, so the API gives the caller nothing they may not read
/// already.
/// </para>
/// <para>
/// The document names the task hub, the instance and the execution, and lists under <c>events</c> the sequence number,
/// type, event id, timestamp and stored record (<c>raw</c>) of each event, oldest first.
/// </para>
/// </remarks>
internal static class HistoryExport
{
	// The document is saved as a file and never put into markup, so what the payloads hold stays readable.
	private static readonly JsonWriterOptions _writerOptions = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	/// <summary>Reads the history of an execution and writes it.</summary>
	/// <param name="client">The client of the workflow API.</param>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance.</param>
	/// <param name="executionId">The execution.</param>
	/// <param name="destination">Where to write the document; it is left open.</param>
	/// <param name="cancellationToken">A token to stop reading and writing.</param>
	/// <returns>
	/// A task completing with <see langword="null"/> once the whole document is written, or with why it could not be, in
	/// which case what was written is not a whole history and is to be thrown away.
	/// </returns>
	/// <remarks>The reads and writes are canceled through <paramref name="cancellationToken"/>.</remarks>
	public static async Task<string?> TryWriteAsync(
		IWorkflowApiClient client,
		string taskHub,
		string instanceId,
		string executionId,
		Stream destination,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentException.ThrowIfNullOrWhiteSpace(taskHub);
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(executionId);
		ArgumentNullException.ThrowIfNull(destination);

		Utf8JsonWriter writer = new(destination, _writerOptions);

		await using (writer.ConfigureAwait(false))
		{
			writer.WriteStartObject();
			writer.WriteString("taskHub", taskHub);
			writer.WriteString("instanceId", instanceId);
			writer.WriteString("executionId", executionId);
			writer.WriteStartArray("events");

			long? afterSequence = null;

			while (true)
			{
				ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>>? response = await WorkflowApiCall
					.TrySendAsync(
						() => client.GetWorkflowHistoryPageAsync(taskHub, instanceId, executionId, afterSequence, HistoryPages.PAGE_SIZE, summary: false, cancellationToken),
						cancellationToken)
					.ConfigureAwait(false);

				if (response is not { IsSuccessStatusCode: true, Content: { } page })
				{
					return WorkflowApiCall.DescribeRefusal("export the history", response);
				}

				foreach (WorkflowHistoryEventResponse entry in page)
				{
					Write(writer, entry);
				}

				await writer.FlushAsync(cancellationToken).ConfigureAwait(false);

				// A page that is not full carries no header: it is the last one.
				if (HistoryPages.NextSequence(response) is not { } next)
				{
					break;
				}

				// A cursor that does not move on would be read for ever.
				if (next <= afterSequence)
				{
					return "Could not export the history: the API did not move on to the next page.";
				}

				afterSequence = next;
			}

			writer.WriteEndArray();
			writer.WriteEndObject();
		}

		return null;
	}

	private static void Write(Utf8JsonWriter writer, WorkflowHistoryEventResponse entry)
	{
		writer.WriteStartObject();
		writer.WriteNumber("sequenceNumber", entry.SequenceNumber);

		if (entry.EventType is { } eventType)
		{
			writer.WriteString("eventType", eventType);
		}

		if (entry.EventId is { } eventId)
		{
			writer.WriteNumber("eventId", eventId);
		}

		if (entry.Timestamp is { } timestamp)
		{
			writer.WriteString("timestamp", timestamp);
		}

		if (entry.Raw is { } raw)
		{
			writer.WritePropertyName("raw");
			raw.WriteTo(writer);
		}

		writer.WriteEndObject();
	}
}
