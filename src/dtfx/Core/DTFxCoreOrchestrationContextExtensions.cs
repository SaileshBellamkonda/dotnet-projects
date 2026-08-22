// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Castle.DynamicProxy;

using GoldBull.DTFx.Core.Internal;

namespace GoldBull.DTFx.Core;

/// <summary>
/// Provides extension methods for <see cref="EOrchestrationContext"/> to create dynamic proxy-based activity clients with optional retry logic.
/// </summary>
/// <remarks>
/// <para>
/// This static class extends <see cref="EOrchestrationContext"/> with methods to create Castle DynamicProxy instances that intercept
/// interface method calls and automatically schedule them as DTFx activity tasks. This enables a strongly-typed, compile-time-safe
/// approach to activity scheduling that eliminates the need for manual activity name management and serialization.
/// </para>
/// <para>
/// The extension methods support both standard invocation patterns and resilient patterns with automatic retry logic. Service key
/// prefixing is supported for multi-tenant scenarios where activities need to be isolated per tenant.
/// </para>
/// </remarks>
/// <seealso cref="EOrchestrationContext"/>
/// <seealso cref="ProxyGenerator"/>
public static class DTFxCoreOrchestrationContextExtensions
{
	/// <summary>
	/// Gets the thread-safe singleton proxy generator instance for creating dynamic interface proxies.
	/// </summary>
	/// <value>
	/// A <see cref="ProxyGenerator"/> instance that is shared across all proxy creation operations.
	/// </value>
	/// <remarks>
	/// The proxy generator is a singleton to optimize performance by reusing proxy type generation and caching.
	/// Castle DynamicProxy performs caching internally, making singleton usage both safe and efficient.
	/// </remarks>
	private static readonly ProxyGenerator _proxyGenerator = new();

	/// <summary>
	/// Creates a dynamic proxy that converts interface method calls into Durable Task Framework task scheduling operations.
	/// </summary>
	/// <typeparam name="T">The interface type to proxy. Must be an interface with methods decorated with <see cref="ActivityAttribute"/>.</typeparam>
	/// <param name="context">The enhanced orchestration context for task scheduling and orchestration operations.</param>
	/// <param name="serviceKey">Optional service key to prefix activity names for multi-tenant scenarios. When provided, activity names become "{serviceKey}/{activityName}".</param>
	/// <returns>A proxy instance implementing <typeparamref name="T"/> that automatically schedules method calls as DTFx activity tasks.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when <typeparamref name="T"/> is not an interface type.</exception>
	/// <remarks>
	/// <para>
	/// This method creates a Castle DynamicProxy instance that intercepts all method calls on the interface and converts them
	/// into <see cref="OrchestrationContext.ScheduleTask{TResult}(string, string, object[])"/> invocations. The proxy uses reflection
	/// to extract activity names and versions from <see cref="ActivityAttribute"/> decorations on the interface methods.
	/// </para>
	/// <para>
	/// The proxy enables strongly-typed activity scheduling with compile-time safety, eliminating the need for string-based
	/// activity names and manual parameter serialization. All method parameters are automatically serialized and passed to the
	/// activity, and return values are deserialized from the activity result.
	/// </para>
	/// <para>
	/// Usage example:
	/// <code>
	/// IMyActivities client = context.CreateClient&lt;IMyActivities&gt;();
	/// string result = await client.MyActivityAsync(input);
	/// </code>
	/// </para>
	/// </remarks>
	public static T CreateClient<T>(this EOrchestrationContext context, string? serviceKey = null)
		where T : class
	{
		// Validate that the orchestration context is not null
		ArgumentNullException.ThrowIfNull(context);
		EnsureInterface(typeof(T));

		return CreateSchedulingProxy<T>(context, serviceKey);
	}

	/// <summary>
	/// Creates a dynamic proxy with built-in retry logic for resilient activity execution.
	/// </summary>
	/// <typeparam name="T">The interface type to proxy. Must be an interface with methods decorated with <see cref="ActivityAttribute"/>.</typeparam>
	/// <param name="context">The enhanced orchestration context for task scheduling and orchestration operations.</param>
	/// <param name="retryOptions">Configuration for retry behavior including maximum attempts, backoff strategy, and retry timeout settings.</param>
	/// <param name="serviceKey">Optional service key to prefix activity names for multi-tenant scenarios. When provided, activity names become "{serviceKey}/{activityName}".</param>
	/// <returns>A proxy instance implementing <typeparamref name="T"/> with automatic retry logic applied to all method calls.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> or <paramref name="retryOptions"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when <typeparamref name="T"/> is not an interface type.</exception>
	/// <remarks>
	/// <para>
	/// This method creates a two-layer proxy: the inner layer handles activity scheduling (via <see cref="CreateClient{T}(EOrchestrationContext, string?)"/>),
	/// and the outer layer applies automatic retry logic based on the provided <paramref name="retryOptions"/>. When an activity fails,
	/// the retry logic automatically reschedules the activity according to the configured backoff strategy and maximum attempt count.
	/// </para>
	/// <para>
	/// The retry proxy uses DTFx's built-in retry capabilities through <see cref="OrchestrationContext.ScheduleWithRetry{TResult}(string, string, RetryOptions, object[])"/>,
	/// ensuring that retry state is persisted and survives orchestration replays and worker restarts.
	/// </para>
	/// <para>
	/// Usage example:
	/// <code>
	/// var retryOptions = new RetryOptions(TimeSpan.FromSeconds(5), maxNumberOfAttempts: 3);
	/// IMyActivities client = context.CreateRetryableClient&lt;IMyActivities&gt;(retryOptions);
	/// string result = await client.MyActivityAsync(input);
	/// </code>
	/// </para>
	/// </remarks>
	public static T CreateRetryableClient<T>(this EOrchestrationContext context,
		RetryOptions retryOptions,
		string? serviceKey = null
		)
		where T : class
	{
		// Validate that the orchestration context and the retry options are not null
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(retryOptions);
		EnsureInterface(typeof(T));

		// Create a scheduling proxy for the interface
		T scheduleProxy = CreateSchedulingProxy<T>(context, serviceKey);
		// Create a retry interceptor to wrap method calls with retry logic
		IInterceptor retryProxy = new RetryProxyInterceptor(context, retryOptions);

		// Generate a proxy instance for the interface with retry logic applied
		return _proxyGenerator.CreateInterfaceProxyWithTarget(scheduleProxy, retryProxy);
	}

	/// <summary>
	/// Refuses a client type that is not an interface.
	/// </summary>
	/// <param name="clientType">The type a client was asked for.</param>
	/// <exception cref="InvalidOperationException">Thrown when <paramref name="clientType"/> is not an interface type.</exception>
	private static void EnsureInterface(Type clientType)
	{
		if (!clientType.IsInterface)
		{
			throw new InvalidOperationException($"{clientType} must be an interface.");
		}
	}

	/// <summary>
	/// Creates the proxy that turns the calls of an interface into scheduled activities, for arguments that are already checked.
	/// </summary>
	/// <typeparam name="T">The interface type to proxy.</typeparam>
	/// <param name="context">The orchestration context that schedules the activities.</param>
	/// <param name="serviceKey">The optional prefix of the activity names.</param>
	/// <returns>A proxy without a target implementation.</returns>
	private static T CreateSchedulingProxy<T>(EOrchestrationContext context, string? serviceKey)
		where T : class
		=> _proxyGenerator.CreateInterfaceProxyWithoutTarget<T>(new DynamicProxyInterceptor(context, serviceKey));
}
