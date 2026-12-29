// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of the <c>message-id</c> of the requests of a session (RFC 6241 section 4.1).</summary>
public sealed class NetConfMessageIdTests
{
	/// <summary>A decimal counter, so that no two requests of a session share an id.</summary>
	[Fact]
	public void Next_CountsUpFromOne()
	{
		NetConfMessageId ids = new();

		Assert.Equal(["1", "2", "3"], [ids.Next(), ids.Next(), ids.Next()]);
	}

	/// <summary>Concurrent callers never get the same id.</summary>
	[Fact]
	public void Next_IsUniqueAcrossThreads()
	{
		NetConfMessageId ids = new();
		System.Collections.Concurrent.ConcurrentBag<string> taken = [];

		_ = Parallel.For(0, 1000, _ => taken.Add(ids.Next()));

		Assert.Equal(1000, taken.Distinct(StringComparer.Ordinal).Count());
	}
}
