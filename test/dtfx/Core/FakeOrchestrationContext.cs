// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Castle.DynamicProxy;

namespace GoldBull.DTFx.Core;

/// <summary>
/// Builds an orchestration context over a stand-in engine context whose <c>ScheduleTask</c> runs the delegate of the test, so a test sees what a client proxy hands to the engine and what happens when scheduling fails at once.
/// </summary>
internal static class FakeOrchestrationContext
{
	/// <summary>
	/// Creates a context.
	/// </summary>
	/// <param name="onSchedule">Receives the arguments of <c>ScheduleTask</c> (name, version, parameters); it returns the task the engine hands back, or throws.</param>
	/// <returns>The context the client extension methods accept.</returns>
	public static EOrchestrationContext Create(Func<object?[], object?>? onSchedule = null)
	{
		OrchestrationContext engine = new ProxyGenerator().CreateClassProxy<OrchestrationContext>(new EngineInterceptor(onSchedule));
		return new EOrchestrationContext(engine);
	}

	private sealed class EngineInterceptor(Func<object?[], object?>? onSchedule) : IInterceptor
	{
		private static readonly MethodInfo _fromResult = typeof(Task).GetMethod(nameof(Task.FromResult))!;

		public void Intercept(IInvocation invocation)
		{
			if (invocation.Method.Name == nameof(OrchestrationContext.ScheduleTask))
			{
				invocation.ReturnValue = onSchedule?.Invoke(invocation.Arguments);
				return;
			}

			if (invocation.Method.Name == nameof(OrchestrationContext.CreateTimer))
			{
				// A timer of the stand-in fires at once and hands back its state. CreateTimer is generic, so the type arguments are present.
				invocation.ReturnValue = _fromResult.MakeGenericMethod(invocation.GenericArguments!).Invoke(null, [invocation.Arguments[1]]);
				return;
			}

			if (!invocation.Method.IsAbstract)
			{
				invocation.Proceed();
				return;
			}

			Type returnType = invocation.Method.ReturnType;
			invocation.ReturnValue = returnType != typeof(void) && returnType.IsValueType ? Activator.CreateInstance(returnType) : null;
		}
	}
}
