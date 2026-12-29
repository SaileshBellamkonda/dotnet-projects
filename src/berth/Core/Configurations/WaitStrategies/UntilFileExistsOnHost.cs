// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.WaitStrategies;

internal class UntilFileExistsOnHost(string file) : IWaitUntil
{
	private readonly string _file = file;

	public Task<bool> UntilAsync(IContainer container) => Task.FromResult(File.Exists(_file));
}
