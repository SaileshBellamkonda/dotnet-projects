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

	/// <summary>Puts these faults in front of a store.</summary>
	/// <param name="inner">The store that answers when no fault is set.</param>
	/// <returns>The store to hand to the client.</returns>
	public IWorkflowStore Wrap(IWorkflowStore inner)
	{
		IWorkflowStore proxy = DispatchProxy.Create<IWorkflowStore, Proxy>();
		Proxy faulting = (Proxy)proxy;
		faulting.Inner = inner;
		faulting.Faults = this;
		return proxy;
	}

	/// <summary>The store interface, forwarded call by call. <see cref="DispatchProxy"/> derives from it at run time.</summary>
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy derives from it at run time.")]
	[SuppressMessage("Performance", "CA1812", Justification = "DispatchProxy creates the instance.")]
	internal class Proxy : DispatchProxy
	{
		internal IWorkflowStore? Inner { get; set; }

		internal StoreFaults? Faults { get; set; }

		/// <inheritdoc/>
		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
		{
			ArgumentNullException.ThrowIfNull(targetMethod);

			Exception? fault = Faults!.Everything
				?? (targetMethod.Name == nameof(IWorkflowStore.CreateWorkflowAsync) ? Faults.Create : null);

			return fault is null
				? targetMethod.Invoke(Inner, BindingFlags.DoNotWrapExceptions, binder: null, args, culture: null)
				: throw fault;
		}
	}
}
