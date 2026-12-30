// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.WaitStrategies;

internal class UntilFileExistsInContainer(string file) : IWaitUntil
{
	private readonly string _file = file;

	public async Task<bool> UntilAsync(IContainer container)
	{
		try
		{
			_ = await container.ReadFileAsync(_file)
				.ConfigureAwait(false);

			return true;
		}
		catch (FileNotFoundException)
		{
			return false;
		}
	}
}
