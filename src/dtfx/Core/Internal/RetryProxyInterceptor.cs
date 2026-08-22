// ----------------------------------------------------------------------------------
// Copyright Microsoft Corporation
// Copyright (c) 2026 Sailesh Bellamkonda
// Licensed under the Apache License, Version 2.0 (the "License"); you may not use this file except in compliance
// with the License. You may obtain a copy of the License at http://www.apache.org/licenses/LICENSE-2.0
// Unless required by applicable law or agreed to in writing, software distributed under the License is distributed
// on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for
// the specific language governing permissions and limitations under the License.
// Changed: this file is a modified copy of RetryProxy of DurableTask.Core (https://github.com/Azure/durabletask).
// ----------------------------------------------------------------------------------

using Castle.DynamicProxy;

namespace GoldBull.DTFx.Core.Internal;

/// <summary>
/// Interceptor that adds retry logic to DTFx activity method calls using Castle DynamicProxy.
/// Forked from DurableTask.Core.RetryProxy for improved orchestration context integration.
/// </summary>
/// <param name="context">The orchestration context for retry operations.</param>
/// <param name="retryOptions">Configuration options for retry behavior.</param>
/// <remarks>
/// Uses reflection and method caching for type-safe retry operations. Validates all intercepted methods return Task or Task&lt;T&gt;.
/// Maintains deterministic behavior required by orchestration replay semantics.
/// </remarks>
internal sealed class RetryProxyInterceptor(EOrchestrationContext context,
	RetryOptions retryOptions) : IInterceptor
{
	/// <summary>
	/// Cached reflection info for the non-public InvokeWithRetryAsync method.
	/// Used to create generic method invocations for retry logic with optimal performance.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This field caches the MethodInfo for the generic InvokeWithRetryAsync&lt;TReturnType&gt; method
	/// to avoid repeated reflection operations during method interception. The cached MethodInfo
	/// is used to create type-specific generic methods at runtime based on the intercepted method's
	/// return type, enabling strongly-typed retry operations while maintaining performance.
	/// </para>
	/// <para>
	/// The method is located using BindingFlags.Instance | BindingFlags.NonPublic to access
	/// the private generic method, and an exception is thrown if the method is not found,
	/// indicating a critical internal error that would prevent retry functionality.
	/// </para>
	/// </remarks>
	/// <exception cref="MissingMemberException">Thrown during static initialization if the InvokeWithRetryAsync method is not found, indicating an internal implementation error.</exception>
	private static readonly MethodInfo _invokeWithRetryMethodInfo = typeof(RetryProxyInterceptor).GetMethod(
		nameof(InvokeWithRetryAsync),
		BindingFlags.Instance | BindingFlags.NonPublic
		)
		?? throw new MissingMemberException($"Method '{nameof(InvokeWithRetryAsync)}' not found. Type Name: {nameof(RetryProxyInterceptor)}");

	/// <summary>
	/// Intercepts method calls and wraps them with comprehensive retry logic based on the configured retry options.
	/// Validates method signatures and creates appropriate retry wrappers for both void and value-returning Task methods.
	/// </summary>
	/// <param name="invocation">The method invocation details including target method, parameters, and context information.</param>
	/// <exception cref="InvalidOperationException">Thrown when the intercepted method doesn't return a Task or Task&lt;T&gt;, as retry logic requires asynchronous operations.</exception>
	/// <exception cref="MissingMemberException">Thrown when the cached InvokeWithRetryAsync method info cannot be found, indicating an internal reflection error.</exception>
	/// <remarks>
	/// <para>
	/// This method is the core interception point that analyzes the intercepted method and applies appropriate
	/// retry logic based on the method's return type signature:
	/// </para>
	/// <para>
	/// For methods returning Task (void async methods):
	/// <list type="bullet">
	///   <item>Treats them as Task&lt;object&gt; internally for consistent retry handling</item>
	///   <item>The actual return value is null, but retry logic still applies to exceptions</item>
	/// </list>
	/// </para>
	/// <para>
	/// For methods returning Task&lt;T&gt; (value-returning async methods):
	/// <list type="bullet">
	///   <item>Extracts the generic type parameter T from the Task&lt;T&gt; return type</item>
	///   <item>Creates a strongly-typed generic method for InvokeWithRetryAsync&lt;T&gt;</item>
	///   <item>Invokes the generic retry logic with proper type safety</item>
	/// </list>
	/// </para>
	/// <para>
	/// The method performs runtime type analysis to ensure type safety while maintaining
	/// the flexibility to handle any valid Task-returning method signature. All retry
	/// operations are integrated with the DTFx orchestration context to ensure durable
	/// and deterministic retry behavior.
	/// </para>
	/// <para>
	/// Validation ensures that only asynchronous methods are intercepted, as retry logic
	/// requires the ability to await and handle async exceptions appropriately within
	/// the DTFx execution model.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // The interceptor handles different method signatures automatically:
	///
	/// // For Task methods (void async):
	/// public async Task ProcessDataAsync(Data data) 
	/// // → Intercepted as InvokeWithRetryAsync&lt;object&gt;
	///
	/// // For Task&lt;T&gt; methods (value-returning async):
	/// public async Task&lt;ProcessResult&gt; ProcessDataAsync(Data data)
	/// // → Intercepted as InvokeWithRetryAsync&lt;ProcessResult&gt;
	///
	/// // Invalid methods throw InvalidOperationException:
	/// public void ProcessData(Data data) // ❌ Not a Task
	/// public ProcessResult ProcessDataSync(Data data) // ❌ Not a Task
	/// </code>
	/// </example>
	public void Intercept(IInvocation invocation)
	{
		// Get the return type of the intercepted method
		Type returnType = invocation.Method.ReturnType;

		// Ensure the method returns a Task or Task<T>
		if (!typeof(Task).IsAssignableFrom(returnType))
		{
			throw new InvalidOperationException($"Invoked method must return a task. Current return type is {returnType}");
		}

		// If the method returns Task (no result), schedule as Task<object> with retry
		if (returnType == typeof(Task))
		{
			invocation.ReturnValue = InvokeWithRetryAsync<object>(invocation);
			return;
		}

		// For Task<T>, get the generic type argument
		returnType = invocation.Method.ReturnType.GetGenericArguments().Single();
		// Create a generic method for InvokeWithRetryAsync<T>
		MethodInfo genericInvokeMethod = _invokeWithRetryMethodInfo.MakeGenericMethod(returnType);
		// Invoke the generic retry method
		invocation.ReturnValue = genericInvokeMethod.Invoke(this, [invocation]);
	}

	/// <summary>
	/// Executes the intercepted method with comprehensive retry logic using the configured retry options and DTFx integration.
	/// Creates a retry interceptor that handles failures, implements backoff strategies, and maintains orchestration determinism.
	/// </summary>
	/// <typeparam name="TReturnType">The return type of the intercepted method's Task result. Can be any serializable type supported by DTFx.</typeparam>
	/// <param name="invocation">The method invocation details including target object, method, and parameters for execution.</param>
	/// <returns>
	/// A <see cref="Task{TReturnType}"/> representing the result of the method execution after applying the configured retry policy.
	/// The result may be null for methods that return Task (void async methods treated as Task&lt;object&gt;).
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when the invocation target or method is invalid for retry execution.</exception>
	/// <exception cref="TaskCanceledException">Thrown when the retry operation is cancelled or times out according to the retry policy.</exception>
	/// <remarks>
	/// <para>This method implements the core retry logic by:</para>
	/// <para>
	/// <list type="number">
	///   <item>Creating a local function that performs the actual method invocation</item>
	///   <item>Wrapping that function with a DTFx RetryInterceptor that implements the retry policy</item>
	///   <item>Executing the retry logic within the orchestration context for durable behavior</item>
	/// </list>
	/// </para>
	/// <para>
	/// The retry logic is fully integrated with DTFx's orchestration model, ensuring:
	/// <list type="bullet">
	///   <item>All retry attempts are deterministically replayed during orchestration recovery</item>
	///   <item>Backoff delays use durable timers that survive process restarts</item>
	///   <item>Retry state is persisted as part of the orchestration history</item>
	///   <item>Exception handling respects DTFx serialization requirements</item>
	/// </list>
	/// </para>
	/// <para>
	/// The local function RetryCallAsync performs the actual method invocation by:
	/// <list type="bullet">
	///   <item>Getting the concrete method implementation from the invocation</item>
	///   <item>Invoking the method with the original parameters</item>
	///   <item>Casting the result to the expected Task&lt;TReturnType&gt; for type safety</item>
	/// </list>
	/// </para>
	/// <para>
	/// Performance considerations:
	/// <list type="bullet">
	///   <item>ConfigureAwait(false) is intentionally not used to maintain DTFx context</item>
	///   <item>Method invocation overhead is minimal for successful operations</item>
	///   <item>Retry logic only activates when exceptions occur</item>
	///   <item>All operations respect DTFx deterministic execution requirements</item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // This method is called internally for each intercepted method:
	///
	/// // For a method like: Task&lt;string&gt; GetDataAsync(int id)
	/// // The retry logic wraps it as:
	/// Task&lt;string&gt; RetryCallAsync() => (Task&lt;string&gt;)method.Invoke(target, [id]);
	///
	/// // The RetryInterceptor handles:
	/// // - Initial attempt
	/// // - Configurable retry attempts on failure
	/// // - Exponential backoff with jitter
	/// // - Integration with orchestration timers
	/// // - Deterministic behavior for replay scenarios
	/// </code>
	/// </example>
	/// <seealso cref="RetryInterceptor{T}"/>
	/// <seealso cref="RetryOptions"/>
	private async Task<TReturnType?> InvokeWithRetryAsync<TReturnType>(IInvocation invocation)
	{
		// Local function to invoke the actual method as Task<TReturnType>
		Task<TReturnType> RetryCallAsync()
		{
			try
			{
				return (Task<TReturnType>)invocation.GetConcreteMethod().Invoke(invocation.InvocationTarget, invocation.Arguments)!;
			}
			catch (TargetInvocationException ex) when (ex.InnerException is not null)
			{
				// The retry policy and the orchestration must see the failure itself, not the wrapper of the reflection call
				ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
				throw;
			}
		}

		// Create a retry interceptor with the orchestration context and retry options
		RetryInterceptor<TReturnType> retryInterceptor = new(context.BaseContext, retryOptions, RetryCallAsync);

		// Execute the retry logic and return the result
		return await retryInterceptor.Invoke().ConfigureAwait(true);
	}
}
