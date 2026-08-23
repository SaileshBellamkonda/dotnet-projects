// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Provides lazy initialization of gRPC log client instances with keyed service resolution support.
/// </summary>
/// <param name="service">The <see cref="IServiceProvider"/> used to resolve the gRPC log client instance.</param>
/// <param name="serviceKey">Optional service key for named/keyed client resolution. If <see langword="null"/>, resolves the default client.</param>
/// <remarks>
/// Defers gRPC client creation until first access to optimize startup performance. Supports both default and keyed service patterns with thread-safe publication.
/// </remarks>
/// <seealso cref="Log.LogClient"/>
/// <seealso cref="Lazy{T}"/>
internal sealed class LazyGrpcLogClient(IServiceProvider service, string? serviceKey)
{
	/// <summary>
	/// Gets the lazy-initialized gRPC log client instance.
	/// </summary>
	/// <value>A <see cref="Lazy{T}"/> containing the <see cref="Log.LogClient"/> instance.</value>
	/// <remarks>
	/// <para>
	/// Client is resolved using keyed or default service resolution. A resolution that throws is not kept
	/// (<see cref="LazyThreadSafetyMode.PublicationOnly"/>), so the next access resolves again.
	/// </para>
	/// <para>
	/// Concurrent first callers may resolve the client more than once; the first value published is the one every caller gets.
	/// </para>
	/// </remarks>
	public Lazy<Log.LogClient> LogClient { get; } = new Lazy<Log.LogClient>(() => !string.IsNullOrWhiteSpace(serviceKey)
			? service.GetRequiredKeyedService<Log.LogClient>(serviceKey)
			: service.GetRequiredService<Log.LogClient>(), LazyThreadSafetyMode.PublicationOnly);
}
