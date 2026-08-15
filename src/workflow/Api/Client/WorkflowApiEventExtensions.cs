// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// Reads the events stream of one workflow instance of the workflow REST API: a sequence of what changed, each item
/// available as soon as the server has written it.
/// </summary>
/// <remarks>
/// <strong>What a stream is.</strong> A server-sent event stream that stays open: <see cref="WorkflowLiveEventKind.Resync"/>
/// first, then <see cref="WorkflowLiveEventKind.Change"/> for each change as it is committed, and comment lines in between
/// that only keep the connection from being cut. The sequence ends when the server closes the stream, which it does when
/// it stops, and otherwise never: the cancellation token of each method is how a reader stops. After an end or
/// an error a reader opens the stream again, after a pause, and is told to read again by the first item.
/// <para>
/// <strong>Errors.</strong> A refusal is an <see cref="HttpRequestException"/> whose <see cref="HttpRequestException.StatusCode"/>
/// says why: <c>404</c> (an unknown instance), <c>501</c> (the deployment has no live updates; read on a timer), <c>401</c>
/// and <c>403</c>. A <c>200</c> that is not an event stream, as a proxy's own page is, is one too, with no status code of
/// its own. A connection that is lost while reading throws what the connection throws.
/// </para>
/// <para>
/// <strong>How it reads.</strong> The request is sent with <see cref="HttpCompletionOption.ResponseHeadersRead"/> (Refit does
/// so for every request), so that the response is handed over when its headers arrive and not when its body ends, and the
/// body is parsed by the framework's own <c>System.Net.ServerSentEvents</c> as it arrives. Reading it is not bound by
/// <see cref="HttpClient.Timeout"/>, which covers the wait for the headers only. A response is disposed with the
/// enumeration. <strong>In Blazor WebAssembly</strong>, .NET 10 is expected to stream response bodies by default, which has not
/// been verified in a browser. Nothing is set here: <c>SetBrowserResponseStreamingEnabled</c> is in the WebAssembly package,
/// which this client does not reference, so a WebAssembly host that must force it does so on the request, in a handler of its
/// own <see cref="HttpClient"/>.
/// </para>
/// <para>
/// <strong>Through a forwarder.</strong> The request carries <c>Accept: text/event-stream</c>, which the UI's forwarder takes
/// as the sign to drop its activity timeout for a connection; without it, a stream that is quiet for 100 seconds is cut. The
/// server's heartbeat comment, every 15 seconds by default, keeps any other proxy's timeout from doing the same.
/// </para>
/// </remarks>
public static class WorkflowApiEventExtensions
{
	private const string RESYNC_EVENT = "resync";

	private const string CHANGE_EVENT = "change";

	/// <summary>Follows one workflow instance.</summary>
	/// <param name="client">The client to read with.</param>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to follow. It must exist when the stream is opened, which is a <c>404</c> otherwise.</param>
	/// <param name="cancellationToken">A token to observe while waiting for, and reading, the stream.</param>
	/// <returns>The items of the stream, each one as soon as it has arrived.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="taskHub"/> or <paramref name="instanceId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// Nothing is sent until the sequence is enumerated. Enumerating throws <see cref="HttpRequestException"/> for a response that
	/// is not a stream (see the type's remarks), and <see cref="OperationCanceledException"/> once
	/// <paramref name="cancellationToken"/> is canceled. Offer it only where <see cref="EntrypointResponse.Features"/> reports
	/// <see cref="WorkflowApiFeatureNames.WORKFLOW_EVENTS"/> and the caller satisfies <see cref="WorkflowApiPolicyNames.WORKFLOWS_READ"/>.
	/// </remarks>
	public static IAsyncEnumerable<WorkflowLiveEvent> WatchWorkflowEventsAsync(
		this IWorkflowApiClient client,
		string taskHub,
		string instanceId,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentException.ThrowIfNullOrWhiteSpace(taskHub);
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		return ReadAsync(token => client.OpenWorkflowEventsAsync(taskHub, instanceId, token), cancellationToken);
	}

	/// <summary>Opens a stream and yields its items as they arrive.</summary>
	/// <param name="open">Sends the request and completes with the response when its headers have arrived.</param>
	/// <param name="cancellationToken">A token to observe while waiting for, and reading, the stream.</param>
	/// <returns>The items of the stream.</returns>
	private static async IAsyncEnumerable<WorkflowLiveEvent> ReadAsync(
		Func<CancellationToken, Task<HttpResponseMessage>> open,
		[EnumeratorCancellation] CancellationToken cancellationToken)
	{
		using HttpResponseMessage response = await open(cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw new HttpRequestException(
				$"The events stream was refused: {(int)response.StatusCode} ({response.ReasonPhrase}).",
				inner: null,
				response.StatusCode);
		}

		// A proxy's page or a login redirect that ends in 200 would parse as a stream with nothing in it, which a reader
		// would take for a server that never has anything to say.
		if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
		{
			throw new HttpRequestException(
				$"The response is not an event stream: its content type is '{response.Content.Headers.ContentType?.MediaType}'.");
		}

		Stream body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
		await using (body.ConfigureAwait(false))
		{
			// Comment lines are skipped by the parser and never reach this loop, which is what lets a heartbeat be one.
			await foreach (SseItem<string> item in SseParser.Create(body).EnumerateAsync(cancellationToken).ConfigureAwait(false))
			{
				if (Parse(item) is { } liveEvent)
				{
					yield return liveEvent;
				}
			}
		}
	}

	/// <summary>Reads one event of the stream.</summary>
	/// <param name="item">The event the parser took off the stream.</param>
	/// <returns>The item, or <see langword="null"/> for an event this client does not know, which a newer server may send.</returns>
	/// <remarks>
	/// A <c>change</c> whose data cannot be read is reported as <see cref="WorkflowLiveEventKind.Resync"/>: it says that
	/// something changed, so the one answer that cannot miss it is to read again.
	/// </remarks>
	private static WorkflowLiveEvent? Parse(SseItem<string> item)
	{
		switch (item.EventType)
		{
			case RESYNC_EVENT:
				return new WorkflowLiveEvent { Kind = WorkflowLiveEventKind.Resync };

			case CHANGE_EVENT:
				return ParseChange(item.Data) ?? new WorkflowLiveEvent { Kind = WorkflowLiveEventKind.Resync };

			default:
				return null;
		}
	}

	/// <summary>Reads the data of a <c>change</c> event: <c>{"instanceId", "executionId", "kind"}</c>.</summary>
	/// <param name="data">The data, which a stream writes on one line.</param>
	/// <returns>The change, or <see langword="null"/> when the data is not that object.</returns>
	private static WorkflowLiveEvent? ParseChange(string data)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(data);
			JsonElement root = document.RootElement;

			if (root.ValueKind == JsonValueKind.Object
				&& root.TryGetProperty("instanceId", out JsonElement instanceId) && instanceId.ValueKind == JsonValueKind.String
				&& root.TryGetProperty("executionId", out JsonElement executionId) && executionId.ValueKind == JsonValueKind.String
				&& root.TryGetProperty("kind", out JsonElement kind) && kind.ValueKind == JsonValueKind.String)
			{
				return new WorkflowLiveEvent
				{
					Kind = WorkflowLiveEventKind.Change,
					InstanceId = instanceId.GetString()!,
					ExecutionId = executionId.GetString()!,
					ChangeKind = kind.GetString()!,
				};
			}
		}
		catch (JsonException)
		{
			// Not an object this client can read: the caller turns it into a resync.
		}

		return null;
	}
}
