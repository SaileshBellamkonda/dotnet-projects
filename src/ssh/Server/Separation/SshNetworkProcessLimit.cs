// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Separation;

/// <summary>Counts the network processes of one server against its limit.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshNetworkProcessLimit
{
	private int _running;

	/// <summary>Takes a place for one more process.</summary>
	/// <param name="maximum">How many there may be, which a reload may have changed.</param>
	/// <returns><see langword="false"/> when there is no place.</returns>
	public bool TryTake(int maximum)
	{
		if (Interlocked.Increment(ref _running) <= maximum)
		{
			return true;
		}

		Give();

		return false;
	}

	/// <summary>Gives back a place that was taken.</summary>
	public void Give() => Interlocked.Decrement(ref _running);
}
