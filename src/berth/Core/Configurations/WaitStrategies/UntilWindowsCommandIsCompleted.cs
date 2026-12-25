// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	internal class UntilWindowsCommandIsCompleted : UntilUnixCommandIsCompleted
	{
		public UntilWindowsCommandIsCompleted(string command)
			: this("PowerShell", "-Command", command)
		{
		}

		public UntilWindowsCommandIsCompleted(params string[] command)
			: base(command)
		{
		}
	}
}
