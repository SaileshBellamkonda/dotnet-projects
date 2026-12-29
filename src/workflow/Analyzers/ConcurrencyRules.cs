// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// The rules about code that leaves the single replay thread of a workflow: work scheduled elsewhere, awaits that drop
/// the replay context and blocking waits.
/// </summary>
internal static class ConcurrencyRules
{
	private const string TASKS = "System.Threading.Tasks";
	private const string THREADING = "System.Threading";

	/// <summary>
	/// The value of <c>ConfigureAwaitOptions.ContinueOnCapturedContext</c>.
	/// </summary>
	private const int CONTINUE_ON_CONTEXT = 1;

	/// <summary>
	/// Finds the rule a member use breaks.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns>The rule, or <see langword="null"/> when none applies.</returns>
	public static DiagnosticDescriptor? Match(MemberUse use)
	{
		if (SchedulesElsewhere(use))
		{
			return DiagnosticDescriptors.OtherScheduler;
		}

		if (DropsTheContext(use))
		{
			return DiagnosticDescriptors.LeavesContext;
		}

		return Blocks(use) ? DiagnosticDescriptors.BlockingWait : null;
	}

	private static bool SchedulesElsewhere(MemberUse use) => use.Name switch
	{
		"Run" => use.IsOn(TASKS, "Task"),
		"Delay" => use.IsOn(TASKS, "Task") || IsTimeProviderExtension(use),
		"CreateCancellationTokenSource" => IsTimeProviderExtension(use),

		// Only a wait with a timeout starts a timer.
		"WaitAsync" => (use.IsOn(TASKS, "Task") || IsTimeProviderExtension(use)) && TakesATimeout(use),
		"StartNew" => use.IsOn(TASKS, "TaskFactory"),
		"Sleep" => use.IsOn(THREADING, "Thread"),
		"AsParallel" or "Range" or "Repeat" => use.IsOn("System.Linq", "ParallelEnumerable"),
		"CreateTimer" => use.IsOnDerived("System", "TimeProvider"),
		"CancelAfter" => use.IsOnDerived(THREADING, "CancellationTokenSource"),
		WellKnownMemberNames.InstanceConstructorName => StartsATimerOrThread(use),

		// Every member of these two types queues work to the thread pool or reads its state.
		_ => use.IsMethod && (use.IsOn(THREADING, "ThreadPool") || use.IsOn(TASKS, "Parallel")),
	};

	private static bool IsTimeProviderExtension(MemberUse use) => use.IsOn(TASKS, "TimeProviderTaskExtensions");

	private static bool TakesATimeout(MemberUse use)
		=> use.Member is IMethodSymbol method && method.Parameters.Any(static parameter => TypeNames.Is(parameter.Type, "System", "TimeSpan"));

	private static bool StartsATimerOrThread(MemberUse use)
		=> use.IsOn(THREADING, "Thread")
		|| use.IsOn(THREADING, "PeriodicTimer")
		|| use.IsOnDerived(THREADING, "Timer")
		|| use.IsOnDerived("System.Timers", "Timer")
		|| (use.ParameterCount > 0 && use.IsOnDerived(THREADING, "CancellationTokenSource"));

	private static bool DropsTheContext(MemberUse use)
	{
		if (use.Name != "ConfigureAwait" || use.Operation is not IInvocationOperation invocation || !IsAwaitable(use))
		{
			return false;
		}

		// The last parameter says where to resume; a value only known at run time is not judged.
		int last = invocation.TargetMethod.Parameters.Length - 1;
		object? value = invocation.Arguments.FirstOrDefault(argument => argument.Parameter?.Ordinal == last)?.Value.ConstantValue.Value;

		return value switch
		{
			bool continueOnContext => !continueOnContext,
			int options => (options & CONTINUE_ON_CONTEXT) == 0,
			_ => false,
		};
	}

	private static bool IsAwaitable(MemberUse use)
		=> use.IsOn(TASKS, "Task")
		|| use.IsOn(TASKS, "ValueTask")
		|| use.IsOn(TASKS, "TaskAsyncEnumerableExtensions")
		|| use.IsOn("System.Runtime.CompilerServices", "ConfiguredCancelableAsyncEnumerable");

	private static bool Blocks(MemberUse use) => use.Name switch
	{
		"Result" => use.IsOn(TASKS, "Task") || use.IsOn(TASKS, "ValueTask"),
		"Wait" or "WaitAll" or "WaitAny" => use.IsOn(TASKS, "Task"),
		"GetResult" => IsAwaiter(use.Type),
		_ => false,
	};

	// The awaiters of tasks, also the nested ones ConfigureAwait returns.
	private static bool IsAwaiter(INamedTypeSymbol type)
		=> type.Name.EndsWith("Awaiter", StringComparison.Ordinal) && type.ContainingNamespace.ToDisplayString() == "System.Runtime.CompilerServices";
}
