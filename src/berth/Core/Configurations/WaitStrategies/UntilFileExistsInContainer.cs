// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System.IO;
	using System.Threading.Tasks;

	using GoldBull.Berth.Containers;

	internal class UntilFileExistsInContainer : IWaitUntil
	{
		private readonly string _file;

		public UntilFileExistsInContainer(string file)
		{
			_file = file;
		}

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
}
