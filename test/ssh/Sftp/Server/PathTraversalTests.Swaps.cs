// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server.Tests;

// The other writer of a served folder, who puts links where folders and files were while the server works in them.
public sealed partial class PathTraversalTests
{
	// Each returns how often the link took the place of the name, so that a test cannot pass with nothing swapped.
	private static int SwapFolder(string folder, string aside, string outside, CancellationToken stop)
	{
		int swaps = 0;

		while (!stop.IsCancellationRequested)
		{
			if (!Changed(() => Directory.Move(folder, aside)))
			{
				continue;
			}

			if (Changed(() => Directory.CreateSymbolicLink(folder, outside)))
			{
				swaps++;
				Change(() => Directory.Delete(folder));
			}

			Change(() => Directory.Move(aside, folder));
		}

		return swaps;
	}

	private static int SwapFile(string file, string spare, string secret, CancellationToken stop)
	{
		int swaps = 0;

		while (!stop.IsCancellationRequested)
		{
			File.CreateSymbolicLink(spare, secret);
			Change(() => File.Move(spare, file, overwrite: true));
			swaps++;
			File.WriteAllText(spare, "inside");
			Change(() => File.Move(spare, file, overwrite: true));
		}

		return swaps;
	}

	// Windows refuses to move or replace a name while the server has it open, which keeps the server safe there. Such a
	// refusal is tried again; anywhere else it is a failure.
	private static bool Changed(Action change)
	{
		try
		{
			change();

			return true;
		}
		catch (Exception exception) when (OperatingSystem.IsWindows() && exception is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	private static void Change(Action change)
	{
		while (!Changed(change))
		{
			Thread.Yield();
		}
	}
}
