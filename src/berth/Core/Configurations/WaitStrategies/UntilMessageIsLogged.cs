// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.WaitStrategies;

internal class UntilMessageIsLogged(Regex pattern) : IWaitUntil
{
	private readonly Regex _pattern = pattern;

	public UntilMessageIsLogged(string pattern)
		: this(new Regex(pattern))
	{
	}

	public async Task<bool> UntilAsync(IContainer container)
	{
		DateTime maxTime = container.StoppedTime > container.CreatedTime ? container.StoppedTime : container.CreatedTime;

		(string? stdout, string? stderr) = await container.GetLogsAsync(since: maxTime, timestampsEnabled: false)
			.ConfigureAwait(false);

		return _pattern.IsMatch(stdout) || _pattern.IsMatch(stderr);
	}
}
