// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System;
	using System.Collections.Generic;
	using System.Linq;

	/// <inheritdoc cref="IWaitForContainerOS" />
	internal sealed class WaitForContainerUnix : WaitForContainerOS
	{
		/// <inheritdoc />
		public override IWaitForContainerOS UntilCommandIsCompleted(params string[] command)
		{
			return AddCustomWaitStrategy(new UntilUnixCommandIsCompleted(command));
		}

		/// <inheritdoc />
		public override IWaitForContainerOS UntilCommandIsCompleted(string command, Action<IWaitStrategy>? waitStrategyModifier = null)
		{
			return AddCustomWaitStrategy(new UntilUnixCommandIsCompleted(command), waitStrategyModifier);
		}

		/// <inheritdoc />
		public override IWaitForContainerOS UntilCommandIsCompleted(IEnumerable<string> command, Action<IWaitStrategy>? waitStrategyModifier = null)
		{
			return AddCustomWaitStrategy(new UntilUnixCommandIsCompleted(command.ToArray()), waitStrategyModifier);
		}

		/// <inheritdoc />
		public override IWaitForContainerOS UntilInternalTcpPortIsAvailable(int containerPort, Action<IWaitStrategy>? waitStrategyModifier = null)
		{
			return AddCustomWaitStrategy(new UntilInternalTcpPortIsAvailableOnUnix(containerPort), waitStrategyModifier);
		}
	}
}
