// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// Configures how the workflow REST API clients send their requests.
/// </summary>
/// <remarks>
/// <para>
/// Bound from the <see cref="SECTION_NAME"/> section, the one that also holds the address of the API, by
/// <c>AddWorkflowUi</c> of the workflow screens. A host that registers a client itself with
/// <see cref="WorkflowApiClientServiceCollectionExtensions.AddWorkflowApiClient"/> binds it in the usual way, for example
/// <c>services.Configure&lt;WorkflowApiClientOptions&gt;(configuration.GetSection(WorkflowApiClientOptions.SECTION_NAME))</c>.
/// The values are read when the clients' handler pipeline is first built, so a change takes effect with a restart.
/// </para>
/// <para>
/// Settable properties, not <c>init</c>: the configuration binder leaves an <c>init</c>-only property at its default
/// without a word.
/// </para>
/// </remarks>
public sealed class WorkflowApiClientOptions
{
	/// <summary>
	/// Gets the section name this type binds from, under a host's own configuration root.
	/// </summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields; only enforced by CA1707 because the type is public, to cross the library/host boundary.")]
	public const string SECTION_NAME = "WorkflowApi";

	/// <summary>
	/// Gets how long a request may wait for the API to answer when nothing is configured: 30 seconds.
	/// </summary>
	public static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Gets the longest <see cref="RequestTimeout"/> that is accepted: 10 minutes.
	/// </summary>
	public static readonly TimeSpan MaximumRequestTimeout = TimeSpan.FromMinutes(10);

	/// <summary>
	/// Gets or sets how long a request waits for the API to answer before the client gives up.
	/// </summary>
	/// <value>
	/// More than zero and at most <see cref="MaximumRequestTimeout"/>; <see cref="DefaultRequestTimeout"/> by default.
	/// Configured as <c>WorkflowApi:RequestTimeout</c>, for example <c>00:00:45</c>.
	/// </value>
	/// <remarks>
	/// <para>
	/// A screen that is rendered on the server waits for the calls it makes, so against an API that never answers it would
	/// wait for as long as the <see cref="HttpClient"/> does, 100 seconds unless set otherwise. The limit applies to the
	/// wait for the answer to arrive, as <see cref="HttpClient.Timeout"/> does: the reading of a body that is already
	/// arriving is not cut. The stream of events of a workflow instance is not limited at all, because it stays open
	/// by design.
	/// </para>
	/// <para>
	/// When it runs out, the call fails with an <see cref="HttpRequestException"/> whose
	/// <see cref="Exception.InnerException"/> is a <see cref="WorkflowApiTimeoutException"/> (a <see cref="TimeoutException"/>),
	/// which a caller treats like any other failure to reach the API. It is not an <see cref="OperationCanceledException"/>,
	/// which means that the caller itself gave up.
	/// </para>
	/// <para>
	/// The operations that legitimately run long on the server, such as a maintenance round, are limited by
	/// <see cref="LongRequestTimeout"/> instead.
	/// </para>
	/// </remarks>
	public TimeSpan RequestTimeout { get; set; } = DefaultRequestTimeout;

	/// <summary>
	/// Gets how long a long-running request may wait for the API to answer when nothing is configured: 10 minutes.
	/// </summary>
	public static readonly TimeSpan DefaultLongRequestTimeout = TimeSpan.FromMinutes(10);

	/// <summary>
	/// Gets the longest <see cref="LongRequestTimeout"/> that is accepted: 1 hour.
	/// </summary>
	public static readonly TimeSpan MaximumLongRequestTimeout = TimeSpan.FromHours(1);

	/// <summary>
	/// Gets or sets how long a request that legitimately runs long on the server waits for the API to answer before the
	/// client gives up.
	/// </summary>
	/// <value>
	/// More than zero and at most <see cref="MaximumLongRequestTimeout"/>; <see cref="DefaultLongRequestTimeout"/> by
	/// default. Configured as <c>WorkflowApi:LongRequestTimeout</c>, for example <c>00:20:00</c>.
	/// </value>
	/// <remarks>
	/// <para>
	/// These are the operations that work through many rows or partitions in one request, which a screen cannot split up:
	/// the maintenance round, deleting a task hub, purging instances by a filter, terminating, suspending or resuming
	/// several instances, scanning the entities of a hub for cleanup and applying a cleanup. Cutting one at the
	/// <see cref="RequestTimeout"/> would report that the API cannot be reached while the server carries on. Each of them
	/// is marked on the client interface, and the marker is read and removed by <see cref="WorkflowApiTimeoutHandler"/>
	/// before the request leaves; it is internal to the clients and is never sent to the API.
	/// </para>
	/// <para>
	/// The failure when it runs out is the same as for <see cref="RequestTimeout"/>.
	/// </para>
	/// </remarks>
	public TimeSpan LongRequestTimeout { get; set; } = DefaultLongRequestTimeout;

	/// <summary>Gets whether a request timeout is one the clients accept.</summary>
	/// <param name="timeout">The timeout to check.</param>
	/// <returns><see langword="true"/> if it is more than zero and at most <see cref="MaximumRequestTimeout"/>; otherwise <see langword="false"/>.</returns>
	internal static bool IsValidRequestTimeout(TimeSpan timeout) => timeout > TimeSpan.Zero && timeout <= MaximumRequestTimeout;

	/// <summary>Gets whether a long request timeout is one the clients accept.</summary>
	/// <param name="timeout">The timeout to check.</param>
	/// <returns><see langword="true"/> if it is more than zero and at most <see cref="MaximumLongRequestTimeout"/>; otherwise <see langword="false"/>.</returns>
	internal static bool IsValidLongRequestTimeout(TimeSpan timeout) => timeout > TimeSpan.Zero && timeout <= MaximumLongRequestTimeout;
}
