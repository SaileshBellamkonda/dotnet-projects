// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System.Threading.Tasks;

	using GoldBull.Berth.Containers;

	internal class UntilUnixCommandIsCompleted : IWaitUntil
	{
		private readonly string[] _command;

		public UntilUnixCommandIsCompleted(string command)
			: this("/bin/sh", "-c", command)
		{
		}

		public UntilUnixCommandIsCompleted(params string[] command)
		{
			_command = command;
		}

		public virtual async Task<bool> UntilAsync(IContainer container)
		{
			var execResult = await container.ExecAsync(_command)
				.ConfigureAwait(false);

			return 0L.Equals(execResult.ExitCode);
		}
	}
}
