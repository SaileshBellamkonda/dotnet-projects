// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Options;

using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>
/// A response that follows a store's change feed as server-sent events for as long as the caller reads it.
/// </summary>
/// <remarks>
/// <strong>Written by hand rather than with <c>TypedResults.ServerSentEvents</c>, which has no comment line.</strong> The
/// framework result writes events only, and a heartbeat sent as an event would be delivered to every reader as one. A
/// comment line (<c>: keepalive</c>) is what the format has for it: every reader, a browser's <c>EventSource</c>
/// included, skips it, and a forwarder or proxy still sees bytes. The frames are the standard ones.
/// <para>
/// <strong>Frames.</strong> <c>event: resync</c> with the data <c>{}</c> for <see cref="WorkflowChangeKind.ResyncRequired"/>,
/// <c>event: change</c> with a <see cref="WorkflowChangeResponse"/> for every other signal, and <c>: keepalive</c> after
/// <see cref="WorkflowApiOptions.EventHeartbeatInterval"/> without a frame. The first frame is always <c>resync</c>, since it
/// is the first item of the feed: a reader reads the state when it arrives and applies what follows. There is no
/// <c>id</c>, and <c>Last-Event-ID</c> is not honoured, because a signal cannot be replayed: every connection starts with
/// <c>resync</c>.
/// </para>
/// <para>
/// <strong>One slow reader costs the others nothing.</strong> A frame is written and flushed before the next signal is
/// taken from the feed, so nothing is buffered here; the feed has a bounded buffer for each watch and combines or drops
/// signals behind a <c>resync</c> when a reader falls behind. The stream ends when the caller goes away or the application
/// stops, and the feed's enumerator is disposed either way.
/// </para>
/// </remarks>
/// <param name="feed">The change feed to follow.</param>
/// <param name="filter">Which changes to follow.</param>
/// <param name="admit">
/// Decides, for each signal and before its frame is written, whether the caller may have it, or <see langword="null"/> to
/// write every one. A signal that is not admitted ends the stream without a frame.
/// </param>
internal sealed class WorkflowEventStreamResult(
	IWorkflowChangeFeed feed,
	WorkflowChangeFilter filter,
	Func<WorkflowChange, CancellationToken, ValueTask<bool>>? admit = null) : IResult, IEndpointMetadataProvider
{
	/// <summary>The media type of the stream.</summary>
	internal const string CONTENT_TYPE = "text/event-stream";

	private static readonly byte[] _resyncFrame = Encoding.UTF8.GetBytes("event: resync\ndata: {}\n\n");

	private static readonly byte[] _keepaliveFrame = Encoding.UTF8.GetBytes(": keepalive\n\n");

	/// <summary>Builds the <c>501</c> problem that both events routes answer for a store without a change feed.</summary>
	/// <returns>The problem result.</returns>
	internal static ProblemHttpResult FacetUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not implement the change-feed facet.",
			statusCode: StatusCodes.Status501NotImplemented);

	/// <summary>Declares the stream as the <c>200</c> of the endpoint, for the OpenAPI document.</summary>
	/// <param name="method">The handler method.</param>
	/// <param name="builder">The endpoint being described.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	public static void PopulateMetadata(MethodInfo method, EndpointBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Metadata.Add(new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(WorkflowChangeResponse), [CONTENT_TYPE]));
	}

	/// <inheritdoc/>
	/// <remarks>Completes when the caller goes away, the application stops, or the feed ends.</remarks>
	public async Task ExecuteAsync(HttpContext httpContext)
	{
		ArgumentNullException.ThrowIfNull(httpContext);

		IServiceProvider services = httpContext.RequestServices;
		TimeSpan heartbeat = services.GetRequiredService<WorkflowApiOptions>().EventHeartbeatInterval;
		TimeProvider time = services.GetService<TimeProvider>() ?? TimeProvider.System;
		JsonSerializerOptions json = services.GetRequiredService<IOptions<HttpJsonOptions>>().Value.SerializerOptions;

		HttpResponse response = httpContext.Response;
		response.ContentType = CONTENT_TYPE;
		response.Headers.CacheControl = "no-store";

		// For a reverse proxy that buffers a response unless told not to. Harmless where there is none.
		response.Headers["X-Accel-Buffering"] = "no";
		httpContext.Features.GetRequiredFeature<IHttpResponseBodyFeature>().DisableBuffering();

		using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(
			httpContext.RequestAborted,
			services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);
		CancellationToken cancellationToken = lifetime.Token;

		// Taken before the response starts, so an argument the feed refuses is still an error response.
		IAsyncEnumerator<WorkflowChange> changes = feed.WatchAsync(filter, cancellationToken).GetAsyncEnumerator(cancellationToken);
		Task<bool>? pending = null;
		try
		{
			// The headers go out now, not with the first frame: a watch may take a while to become live.
			await response.StartAsync(cancellationToken).ConfigureAwait(false);

			// One move is pending at a time and the heartbeat is raced against it: abandoning a pending move and asking
			// again would break the enumerator.
			pending = changes.MoveNextAsync().AsTask();
			while (true)
			{
				using CancellationTokenSource idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				Task quiet = Task.Delay(heartbeat, time, idle.Token);

				Task finished = await Task.WhenAny(pending, quiet).ConfigureAwait(false);

				// A heartbeat timer that ended because the stream is ending is no reason to write: a write after the
				// application began to stop does not fail, so this would otherwise write for as long as the connection stayed.
				cancellationToken.ThrowIfCancellationRequested();

				if (finished == quiet)
				{
					await WriteAsync(response, _keepaliveFrame, cancellationToken).ConfigureAwait(false);
					continue;
				}

				await idle.CancelAsync().ConfigureAwait(false);

				Task<bool> moved = pending;
				pending = null;
				if (!await moved.ConfigureAwait(false))
				{
					break;
				}

				// Ending here, with nothing written, is all the caller learns: no frame carries the refused signal.
				if (admit is not null && !await admit(changes.Current, cancellationToken).ConfigureAwait(false))
				{
					break;
				}

				await WriteAsync(response, Frame(changes.Current, json), cancellationToken).ConfigureAwait(false);
				pending = changes.MoveNextAsync().AsTask();
			}
		}
		catch (Exception exception) when (exception is OperationCanceledException or IOException && cancellationToken.IsCancellationRequested)
		{
			// The caller went away, or the application is stopping: the end of the stream, not a failure.
		}
		finally
		{
			// A move still pending (a write failed while one was) has to finish before the enumerator is disposed, and
			// cancelling is what makes it.
			await lifetime.CancelAsync().ConfigureAwait(false);
			if (pending is not null)
			{
				try
				{
					_ = await pending.ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					// What cancelling the pending move is meant to do.
				}
			}

			await changes.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>Renders a signal as its frame.</summary>
	/// <param name="change">The signal.</param>
	/// <param name="json">The API's JSON settings, which the data of a <c>change</c> frame is written with.</param>
	/// <returns>The bytes of the frame.</returns>
	private static byte[] Frame(WorkflowChange change, JsonSerializerOptions json)
		=> change.Kind == WorkflowChangeKind.ResyncRequired
			? _resyncFrame
			: Encoding.UTF8.GetBytes($"event: change\ndata: {JsonSerializer.Serialize(WorkflowChangeResponse.From(change), json)}\n\n");

	/// <summary>Writes a frame and flushes it, so that a reader has it now and not when the next one fills a buffer.</summary>
	private static async Task WriteAsync(HttpResponse response, ReadOnlyMemory<byte> frame, CancellationToken cancellationToken)
	{
		await response.Body.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
		await response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);
	}
}
