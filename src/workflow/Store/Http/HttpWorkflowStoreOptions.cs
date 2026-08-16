// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Configuration options for <see cref="HttpWorkflowStore"/>.
/// </summary>
public sealed class HttpWorkflowStoreOptions
{
	/// <summary>Gets or sets the remote deployment's base address, e.g. <c>https://workflow-api.internal</c>. Required.</summary>
	public required Uri BaseAddress { get; set; }

	/// <summary>Gets or sets the name of the hub this store instance is bound to. Required.</summary>
	public required string HubName { get; set; }

	/// <summary>Gets or sets the store-plane API key sent as <c>X-API-Key</c> on every request. Required.</summary>
	public required string ApiKey { get; set; }

	/// <summary>
	/// Gets or sets the underlying <see cref="HttpClient.Timeout"/>. Defaults to five minutes.
	/// </summary>
	/// <remarks>
	/// <strong>Must exceed the longest <c>receiveTimeout</c> a caller will ever pass to a claim call.</strong> The
	/// store plane's claim routes are long-poll-shaped: a legitimate empty-queue wait holds the HTTP request open
	/// for up to <c>receiveTimeout</c> before answering with "nothing available." If <see cref="HttpClient.Timeout"/>
	/// is shorter than that, the transport aborts the request first — surfacing as a confusing
	/// <see cref="TaskCanceledException"/> instead of the correct "no work" outcome
	/// (<see langword="null"/>). <see cref="HttpWorkflowStore"/> checks this before every claim call and throws
	/// <see cref="ArgumentOutOfRangeException"/> rather than letting the ambiguous timeout happen.
	/// <para>
	/// The remote server clamps the actual wait to at most 60 seconds regardless of the <c>receiveTimeout</c>
	/// sent, so the default here is generous headroom rather than a duration a well-behaved claim call will ever
	/// approach — a caller passing a very long <c>receiveTimeout</c> gets an early "no work" answer instead of the
	/// full wait, never a client-side timeout.
	/// </para>
	/// </remarks>
	public TimeSpan HttpClientTimeout { get; set; } = TimeSpan.FromMinutes(5);
}
