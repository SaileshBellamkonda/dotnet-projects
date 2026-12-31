// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>The failures a test puts between the workflow client and the in-memory store.</summary>
internal sealed class StoreFaults
{
	/// <summary>Gets or sets what every store call throws, as during an outage.</summary>
	public Exception? Everything { get; set; }

	/// <summary>Gets or sets what only the creation of an instance throws, while reads still answer.</summary>
	public Exception? Create { get; set; }

	/// <summary>Gets or sets what only the read of an instance throws.</summary>
	public Exception? Read { get; set; }

	/// <summary>Puts these faults in front of a store.</summary>
	/// <param name="inner">The store that answers when no fault is set.</param>
	/// <returns>The store to hand to the client.</returns>
	public IWorkflowStore Wrap(IWorkflowStore inner)
		=> FaultProxy.Wrap(inner, (method, _) => Everything ?? method.Name switch
		{
			nameof(IWorkflowStore.CreateWorkflowAsync) => Create,
			nameof(IWorkflowStore.GetWorkflowStateAsync) => Read,
			_ => null,
		});
}

/// <summary>
/// An interface forwarded call by call, unless a test says that a call throws. <see cref="DispatchProxy"/> derives from
/// this class at run time.
/// </summary>
[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy derives from it at run time.")]
[SuppressMessage("Performance", "CA1812", Justification = "DispatchProxy creates the instance.")]
internal class FaultProxy : DispatchProxy
{
	private object? _inner;
	private Func<MethodInfo, object?[]?, Exception?>? _fault;

	/// <summary>Puts faults in front of an implementation.</summary>
	/// <typeparam name="T">The interface.</typeparam>
	/// <param name="inner">What answers a call that does not throw.</param>
	/// <param name="fault">What a call throws, or <see langword="null"/> to forward it.</param>
	/// <returns>The implementation to hand out.</returns>
	public static T Wrap<T>(T inner, Func<MethodInfo, object?[]?, Exception?> fault)
		where T : class
	{
		T proxy = Create<T, FaultProxy>();
		FaultProxy faulting = (FaultProxy)(object)proxy;
		faulting._inner = inner;
		faulting._fault = fault;
		return proxy;
	}

	/// <inheritdoc/>
	protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
	{
		MethodInfo method = targetMethod ?? throw new ArgumentNullException(nameof(targetMethod));

		return _fault!(method, args) is { } fault
			? throw fault
			: method.Invoke(_inner, BindingFlags.DoNotWrapExceptions, binder: null, args, culture: null);
	}
}
