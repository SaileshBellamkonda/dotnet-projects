// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Castle.DynamicProxy;

namespace GoldBull.DTFx.Core.Internal;

/// <summary>
/// Intercepts method calls on DTFx activity interfaces and transparently converts them into Durable Task Framework (DTFx) orchestration task scheduling operations.
/// </summary>
/// <param name="context">The orchestration context used to schedule activity tasks. Must not be <see langword="null"/>.</param>
/// <param name="serviceKey">Optional service key prefix for activity naming, enabling multi-tenancy or logical grouping of activities.</param>
/// <remarks>
/// <para>
/// This internal class leverages Castle DynamicProxy to intercept interface method calls representing DTFx activities, enforcing strict contract validation and converting them into orchestrator-scheduled tasks. It ensures that all intercepted methods:
/// <list type="bullet">
///   <item>Are decorated with <see cref="ActivityAttribute"/> specifying both <c>Name</c> and <c>Version</c>.</item>
///   <item>Return <see cref="Task"/> or <see cref="Task{TResult}"/> for proper orchestration integration.</item>
///   <item>Have arguments (except <see cref="CancellationToken"/>) passed as activity input.</item>
/// </list>
/// </para>
/// <para>
/// Usage scenarios:
/// <list type="bullet">
///   <item>Automated proxy generation for activity interfaces in orchestrations.</item>
///   <item>Centralized enforcement of activity contract and versioning rules.</item>
///   <item>Dynamic composition of activity names for multi-tenant or modular systems.</item>
/// </list>
/// </para>
/// <para>
/// Integration notes:
/// <list type="bullet">
///   <item>Throws <see cref="InvalidOperationException"/> if intercepted methods lack required attributes or return types.</item>
///   <item>Throws <see cref="MissingMethodException"/> if orchestration context does not expose the expected <c>ScheduleTask</c> method.</item>
///   <item>Supports both non-generic and generic activity scheduling, including generic argument metadata for advanced scenarios.</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Example: Registering and using a proxy for an activity interface
/// var proxy = proxyGenerator.CreateInterfaceProxyWithoutTarget&lt;IActivityContract&gt;(new DynamicProxyInterceptor(context, "Customer"));
/// await proxy.DoSomethingAsync("input");
/// </code>
/// </example>
internal sealed class DynamicProxyInterceptor(EOrchestrationContext context, string? serviceKey = null) : IInterceptor
{
	/// <summary>
	/// Cached reflection info for the ScheduleTask method on EOrchestrationContext.
	/// Used to invoke generic scheduling for activity methods.
	/// </summary>
	private static readonly MethodInfo _scheduleMethod = typeof(EOrchestrationContext).GetMethod(
		"ScheduleTask",
		BindingFlags.Instance | BindingFlags.Public,
		[typeof(string), typeof(string), typeof(object[])]
		)
		?? throw new MissingMethodException($"Method 'ScheduleTask' not found. Type Name: {nameof(EOrchestrationContext)}");

	/// <summary>
	/// Intercepts method calls on proxied interfaces and converts them into DTFx task scheduling operations.
	/// Validates that methods have proper ActivityAttribute configuration and return Task types.
	/// </summary>
	/// <param name="invocation">The method invocation details including arguments and return type.</param>
	/// <exception cref="InvalidOperationException">Thrown when method doesn't return Task or lacks ActivityAttribute.</exception>
	/// <exception cref="MissingMethodException">Thrown when ScheduleTask method is not found on context.</exception>
	public void Intercept(IInvocation invocation)
	{
		// Get the return type of the invoked method
		Type returnType = invocation.Method.ReturnType;

		// Ensure the method returns a Task or Task<T>
		if (!typeof(Task).IsAssignableFrom(returnType))
		{
			throw new InvalidOperationException($"Invoked method must return a task. Current return type is {invocation.Method.ReturnType}");
		}

		// Retrieve the ActivityAttribute from the method
		ActivityAttribute? methodActivityAttribute = invocation.Method.GetCustomAttribute<ActivityAttribute>();

		// Validate that the ActivityAttribute exists and has required properties
		if (methodActivityAttribute is null
			|| string.IsNullOrWhiteSpace(methodActivityAttribute.Name)
			|| string.IsNullOrWhiteSpace(methodActivityAttribute.Version))
		{
			throw new InvalidOperationException("Invoked method must have 'Activity' attribute defined, Name and Version properties are mandatory");
		}

		object?[] arguments = [.. invocation.Arguments.Where(a => a?.GetType() != typeof(CancellationToken))];

		// Compose the activity name, optionally prefixing with serviceKey
		string activityName = string.IsNullOrWhiteSpace(serviceKey) ? methodActivityAttribute.Name : $"{serviceKey}/{methodActivityAttribute.Name}";

		// If the method returns Task (no result), schedule as Task<object>
		if (returnType == typeof(Task))
		{
			invocation.ReturnValue = context.ScheduleTask<object>(
				activityName,
				methodActivityAttribute.Version,
				arguments);
			return;
		}

		// For Task<T>, get the generic type argument
		returnType = invocation.Method.ReturnType.GetGenericArguments().Single();
		// Create a generic method for ScheduleTask<T>
		MethodInfo genericScheduleMethod = _scheduleMethod.MakeGenericMethod(returnType);

		// Invoke the generic ScheduleTask<T> method on the orchestration context.
		// If the method is a generic method (e.g., Task<T> with generic arguments), 
		// pass both the generic type metadata and the invocation arguments as a tuple.
		// Otherwise, pass only the invocation arguments.
		object?[] scheduleArguments =
		[
			activityName,
			methodActivityAttribute.Version,
			invocation.GenericArguments?.Length > 0
				?	[
					invocation.GenericArguments
							.Select(x => string.Format(CultureInfo.InvariantCulture, "{0}, {1}", x.FullName, x.Assembly.FullName?.Split(',').First()))
							.ToArray(),
					arguments
					]
				:	arguments,
		];

		try
		{
			invocation.ReturnValue = genericScheduleMethod.Invoke(context, scheduleArguments);
		}
		catch (TargetInvocationException ex) when (ex.InnerException is not null)
		{
			// The orchestration must see the failure itself, not the wrapper of the reflection call
			ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
			throw;
		}
	}
}
