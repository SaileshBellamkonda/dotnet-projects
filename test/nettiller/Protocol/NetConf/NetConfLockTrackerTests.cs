// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of the record of the locks that a session holds.</summary>
public sealed class NetConfLockTrackerTests
{
	/// <summary>A lock is held from its grant to its release; releasing what is not held does nothing.</summary>
	[Fact]
	public void TheHeldLocks()
	{
		NetConfLockTracker tracker = new();
		Assert.False(tracker.Any);

		tracker.Add(NetConfDatastore.Candidate);
		tracker.Add(NetConfDatastore.Candidate);
		tracker.Add(NetConfDatastore.Running);
		tracker.Remove(NetConfDatastore.Candidate);
		tracker.Remove(NetConfDatastore.Startup);

		Assert.Equal([NetConfDatastore.Running], tracker.Held);
		Assert.True(tracker.Any);
	}
}
