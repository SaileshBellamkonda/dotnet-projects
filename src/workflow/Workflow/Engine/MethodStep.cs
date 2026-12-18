// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Runs a reflected method as a step: deserializes a JSON array of arguments positionally into the method's
/// parameters, invokes it, and serializes whatever it returns.
/// </summary>
/// <param name="instance">The object to invoke the method on, or <see langword="null"/> for a static method.</param>
/// <param name="methodInfo">The method to invoke. May be an open generic, in which case its type arguments are resolved per call from the input.</param>
/// <remarks>
/// This is what lets an <em>interface</em> be the unit of authoring — a caller registers every annotated method
/// on a service interface as a step and calls them through a proxy, instead of writing a
/// <see cref="StepDefinition"/> subclass per operation. Lives here rather than in the hosting layer,
/// because "invoke this method as a step" is a capability of the programming model rather than a hosting policy.
/// <para>
/// <strong>It is one half of a format contract.</strong> The other half is whatever produces the input — in this
/// solution, the hosting layer's step client proxy. The two never share code, only the shape between them:
/// normally a flat array of argument values, and for a generic method a two-element array of
/// <c>[typeNames, arguments]</c> with each type name written as <c>"{FullName}, {AssemblyName}"</c>. That shape
/// is pinned by the <c>GenericInvocationArray</c> golden, and a change to either half that the other does not
/// match is a silent runtime failure, not a compile error.
/// </para>
/// <para>
/// Parameters typed <see cref="StepRunContext"/> or <see cref="CancellationToken"/> are supplied here rather than
/// read from the array, because the caller has neither to send — a proxy strips tokens before scheduling. They
/// therefore consume no array position, and a method may declare them anywhere in its signature.
/// </para>
/// </remarks>
public sealed class MethodStep(object? instance, MethodInfo methodInfo) : StepDefinition
{
	/// <summary>Gets the serializer used for the method's arguments and its result.</summary>
	/// <remarks>
	/// Must be the same serializer the scheduling side used, since this is the reading half of that exchange.
	/// The registration extensions set it to the container's <see cref="IPayloadSerializer"/>. The argument array
	/// is still parsed as JSON, so a custom serializer must write and read JSON here.
	/// </remarks>
	public IPayloadSerializer PayloadSerializer { get; init; } = JsonPayloadSerializer.Default;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// A generic type argument could not be resolved from the input, or fewer argument values were supplied than
	/// the method requires.
	/// </exception>
	public override async Task<string?> Run(StepRunContext context, string? input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(methodInfo);

		MethodInfo targetMethod = methodInfo;
		JsonArray arguments = ParseArray(input);

		if (targetMethod.ContainsGenericParameters)
		{
			targetMethod = targetMethod.MakeGenericMethod([.. arguments[0]!.AsArray().Select(ResolveGenericTypeArgument)]);
			arguments = arguments[1]!.AsArray();
		}

		object?[] parameters = PrepareParameters(targetMethod, arguments, context);

		try
		{
			return await SerializeResultAsync(targetMethod, targetMethod.Invoke(instance, parameters)).ConfigureAwait(false);
		}
		catch (TargetInvocationException exception) when (exception.InnerException is not null)
		{
			// Reflection wraps whatever the method threw, and it does so on both routes in: a method that
			// throws before returning a task is wrapped by Invoke above, and one that returns a faulted task
			// is wrapped again when the awaiter's GetResult is invoked reflectively. This is the single place
			// either is undone, so the workflow observes the real failure — its type, its message and its
			// original stack trace — rather than the invocation machinery that carried it.
			ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
			throw; // Unreachable: Throw() never returns, but the compiler cannot see that.
		}
	}

	/// <summary>Parses the input into an argument array, treating an absent input as no arguments.</summary>
	private static JsonArray ParseArray(string? input)
		=> string.IsNullOrWhiteSpace(input) ? [] : JsonNode.Parse(input)!.AsArray();

	/// <summary>Resolves one of the method's generic type arguments from its serialized <c>"{FullName}, {AssemblyName}"</c> form.</summary>
	/// <remarks>The name is trusted: a step is scheduled only by the code of a workflow body, through the step client or <c>ScheduleStep</c>.</remarks>
	/// <exception cref="InvalidOperationException">The type name could not be resolved.</exception>
	private static Type ResolveGenericTypeArgument(JsonNode? typeName)
		=> Type.GetType(typeName?.GetValue<string>() ?? string.Empty, throwOnError: false, ignoreCase: true)
			?? throw new InvalidOperationException($"Could not resolve generic type argument '{typeName}'.");

	/// <summary>Builds the invocation's parameter values in the method's declared order.</summary>
	/// <exception cref="InvalidOperationException">Fewer argument values were supplied than the method requires.</exception>
	private object?[] PrepareParameters(MethodInfo targetMethod, JsonArray arguments, StepRunContext context)
	{
		int position = 0;
		List<object?> parameters = [];

		foreach (ParameterInfo parameter in targetMethod.GetParameters())
		{
			if (parameter.ParameterType == typeof(StepRunContext))
			{
				parameters.Add(context);
			}
			else if (parameter.ParameterType == typeof(CancellationToken))
			{
				parameters.Add(context.CancellationToken);
			}
			else if (position < arguments.Count)
			{
				parameters.Add(PayloadSerializer.Deserialize(arguments[position++]?.ToJsonString(), parameter.ParameterType));
			}
			else if (parameter.IsOptional)
			{
				parameters.Add(parameter.DefaultValue);
			}
			else
			{
				throw new InvalidOperationException(
					$"Step method '{targetMethod.Name}' expects at least {position + 1} argument(s) but only {arguments.Count} were provided.");
			}
		}

		return [.. parameters];
	}

	/// <summary>Serializes the method's return value, awaiting it first when the method returns an awaitable.</summary>
	private async Task<string?> SerializeResultAsync(MethodInfo targetMethod, object? result)
	{
		if (result is not null && targetMethod.ReturnType.GetMethod(nameof(Task.GetAwaiter)) is MethodInfo getAwaiter)
		{
			result = await AwaitViaReflectionAsync(result, getAwaiter).ConfigureAwait(false);
		}

		return PayloadSerializer.Serialize(result);
	}

	/// <summary>Awaits an awaitable known only reflectively, extracting its result once complete.</summary>
	/// <returns>The awaited result, or <see langword="null"/> for a non-generic <see cref="Task"/>.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The awaited method's failure must reach the caller through the completion source whatever its type; narrowing here would leave the source never completed.")]
	private static Task<object?> AwaitViaReflectionAsync(object awaitable, MethodInfo getAwaiterMethod)
	{
		object awaiter = getAwaiterMethod.Invoke(awaitable, null)!;
		Type awaiterType = awaiter.GetType();
		MethodInfo onCompletedMethod = awaiterType.GetMethod(nameof(TaskAwaiter.OnCompleted))!;
		PropertyInfo isCompletedProperty = awaiterType.GetProperty(nameof(TaskAwaiter.IsCompleted))!;
		MethodInfo getResultMethod = awaiterType.GetMethod(nameof(TaskAwaiter.GetResult))!;

		TaskCompletionSource<object?> completionSource = new();

		void CompleteFromAwaiter()
		{
			try
			{
				completionSource.SetResult(getResultMethod.Invoke(awaiter, null));
			}
			catch (Exception exception)
			{
				// Left wrapped on purpose: this runs on whatever thread completed the awaitable, and Run's own
				// handler is the single place the wrapping is undone. Unwrapping here as well would be a second
				// handler for the same wrap, which reads as necessary when it is not.
				completionSource.SetException(exception);
			}
		}

		if ((bool)isCompletedProperty.GetValue(awaiter)!)
		{
			CompleteFromAwaiter();
		}
		else
		{
			onCompletedMethod.Invoke(awaiter, [new Action(CompleteFromAwaiter)]);
		}

		return completionSource.Task;
	}
}
