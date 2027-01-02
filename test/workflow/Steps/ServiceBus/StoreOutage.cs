// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>A workflow client that fails every call while the outage lasts, which the trigger processor takes as a store that is away.</summary>
internal sealed class StoreOutage
{
	private int _calls;

	/// <summary>Gets or sets whether calls fail.</summary>
	public bool Active { get; set; }

	/// <summary>Gets how many calls failed.</summary>
	public int Calls => Volatile.Read(ref _calls);

	/// <summary>Wraps a client.</summary>
	public IWorkflowClient Wrap(IWorkflowClient inner)
	{
		IWorkflowClient proxy = DispatchProxy.Create<IWorkflowClient, Proxy>();
		Proxy failing = (Proxy)(object)proxy;
		failing.Inner = inner;
		failing.Outage = this;
		return proxy;
	}

	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy derives from it at run time.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy creates the instance.")]
	private class Proxy : DispatchProxy
	{
		public IWorkflowClient? Inner { get; set; }

		public StoreOutage? Outage { get; set; }

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
		{
			MethodInfo method = targetMethod ?? throw new ArgumentNullException(nameof(targetMethod));
			if (Outage!.Active)
			{
				_ = Interlocked.Increment(ref Outage._calls);
				throw new IOException("The store is away.");
			}

			return method.Invoke(Inner, BindingFlags.DoNotWrapExceptions, binder: null, args, culture: null);
		}
	}
}
