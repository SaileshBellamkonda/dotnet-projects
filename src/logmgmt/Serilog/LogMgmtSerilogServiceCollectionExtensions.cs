// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Provides extension methods for registering Serilog gRPC logging infrastructure in the dependency injection container.
/// </summary>
/// <remarks>
/// <para>
/// Registers <see cref="LazyGrpcLogClient"/> and <see cref="GrpcLogClientBatchingSink"/> as default or keyed services,
/// supporting multi-tenant and multi-client logging scenarios.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddGrpcLogClientSerilogSink(&quot;4f6c2a1e-8b3d-4c7a-9e55-2d1f0b6a7c91&quot;);
/// // For multi-tenant scenarios:
/// services.AddGrpcLogClientSerilogSink(&quot;b82d5e30-17a4-4f9b-a6c8-5e40d3c9f217&quot;, &quot;tenant1&quot;, &quot;tenant1-client&quot;);
/// </code>
/// </example>
/// <seealso cref="LazyGrpcLogClient"/>
/// <seealso cref="GrpcLogClientBatchingSink"/>
/// <seealso cref="IBatchedLogEventSink"/>
public static class LogMgmtSerilogServiceCollectionExtensions
{
	/// <summary>
	/// Registers Serilog gRPC logging components including lazy gRPC clients and batching sinks.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to register services into.</param>
	/// <param name="applicationId">The unique identifier for the application.</param>
	/// <param name="sinkServiceKey">Optional service key for registering the <see cref="IBatchedLogEventSink"/> as a keyed service.</param>
	/// <param name="grpcLogClientServiceKey">Optional service key for registering the <see cref="LazyGrpcLogClient"/>.</param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="applicationId"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <remarks>
	/// <para>
	/// Registers <see cref="LazyGrpcLogClient"/> and <see cref="GrpcLogClientBatchingSink"/> as default services (when keys are <see langword="null"/>)
	/// or keyed services for multi-tenant scenarios. Uses TryAdd methods to prevent duplicate registrations.
	/// </para>
	/// <para>
	/// The first registration wins: a second call with the same <paramref name="sinkServiceKey"/> (or with none) adds no sink, and its
	/// <paramref name="applicationId"/> and <paramref name="grpcLogClientServiceKey"/> are ignored without an error. Give each sink its
	/// own <paramref name="sinkServiceKey"/>.
	/// </para>
	/// <para>
	/// The method registers an <see cref="IBatchedLogEventSink"/> and the host batches it: when it configures Serilog, it hands the sink to
	/// <c>WriteTo.Sink</c> together with a <c>BatchingOptions</c>, which sets the batch size, the time to buffer, the queue limit and the
	/// time to retry. The gRPC client itself (<c>AddGrpcClient&lt;Log.LogClient&gt;</c>) is registered by the host as well.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Default registration
	/// services.AddGrpcClient&lt;Log.LogClient&gt;(options => options.Address = new Uri(logServiceUrl));
	/// services.AddGrpcLogClientSerilogSink(&quot;4f6c2a1e-8b3d-4c7a-9e55-2d1f0b6a7c91&quot;);
	/// services.AddSerilog((serviceProvider, loggerConfiguration) => loggerConfiguration
	///     .WriteTo.Sink(
	///         serviceProvider.GetRequiredService&lt;IBatchedLogEventSink&gt;(),
	///         new BatchingOptions { BatchSizeLimit = 50, BufferingTimeLimit = TimeSpan.FromSeconds(10), QueueLimit = 1000 }));
	///
	/// // Keyed registration for multi-tenant
	/// services.AddGrpcLogClientSerilogSink(&quot;b82d5e30-17a4-4f9b-a6c8-5e40d3c9f217&quot;, sinkServiceKey: &quot;tenant1&quot;, grpcLogClientServiceKey: &quot;tenant1-client&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="LazyGrpcLogClient"/>
	/// <seealso cref="GrpcLogClientBatchingSink"/>
	public static IServiceCollection AddGrpcLogClientSerilogSink(this IServiceCollection services,
		string applicationId,
		string? sinkServiceKey = null,
		string? grpcLogClientServiceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(applicationId);

		if (string.IsNullOrWhiteSpace(grpcLogClientServiceKey))
		{
			services.TryAddSingleton(serviceProvider => new LazyGrpcLogClient(serviceProvider, grpcLogClientServiceKey));
		}
		else
		{
			services.TryAddKeyedSingleton(grpcLogClientServiceKey, (serviceProvider, _) => new LazyGrpcLogClient(serviceProvider, grpcLogClientServiceKey));
		}

		if (string.IsNullOrWhiteSpace(sinkServiceKey))
		{
			services.TryAddSingleton<IBatchedLogEventSink>(serviceProvider =>
			{
				LazyGrpcLogClient lazyGrpcLogClient = string.IsNullOrWhiteSpace(grpcLogClientServiceKey)
					? serviceProvider.GetRequiredService<LazyGrpcLogClient>()
					: serviceProvider.GetRequiredKeyedService<LazyGrpcLogClient>(grpcLogClientServiceKey);
				return new GrpcLogClientBatchingSink(lazyGrpcLogClient, applicationId);
			});
		}
		else
		{
			services.TryAddKeyedSingleton<IBatchedLogEventSink>(sinkServiceKey, (serviceProvider, _) =>
			{
				LazyGrpcLogClient lazyGrpcLogClient = string.IsNullOrWhiteSpace(grpcLogClientServiceKey)
					? serviceProvider.GetRequiredService<LazyGrpcLogClient>()
					: serviceProvider.GetRequiredKeyedService<LazyGrpcLogClient>(grpcLogClientServiceKey);
				return new GrpcLogClientBatchingSink(lazyGrpcLogClient, applicationId);
			});
		}
		return services;
	}
}
