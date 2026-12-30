// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.WaitStrategies;

internal class UntilUnixCommandIsCompleted(params string[] command) : IWaitUntil
{
	private readonly string[] _command = command;

	public UntilUnixCommandIsCompleted(string command)
		: this("/bin/sh", "-c", command)
	{
	}

	public virtual async Task<bool> UntilAsync(IContainer container)
	{
		ExecResult execResult = await container.ExecAsync(_command)
			.ConfigureAwait(false);

		return 0L.Equals(execResult.ExitCode);
	}
}
