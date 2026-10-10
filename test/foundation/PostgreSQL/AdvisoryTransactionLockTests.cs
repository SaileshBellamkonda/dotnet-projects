// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

/// <summary>
/// Tests of <see cref="AdvisoryTransactionLock"/> that need no server.
/// </summary>
public sealed class AdvisoryTransactionLockTests
{
	/// <summary>
	/// A missing transaction is reported as the argument it is, before its connection is read.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_WithoutATransaction_ThrowsArgumentNullException()
	{
		Assert.Throws<ArgumentNullException>("transaction", () => new AdvisoryTransactionLock(null!));
	}
}
