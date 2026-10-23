// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// The time bounds of the suite: every wait in a test is bounded, so a defect can fail a test but never hang the run.
/// </summary>
internal static class TestTime
{
	/// <summary>The longest a single scripted-device test may run before its token cancels.</summary>
	public static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(90);

	/// <summary>The longest test-level wait for something that should happen "soon".</summary>
	public static readonly TimeSpan Soon = TimeSpan.FromSeconds(15);

	/// <summary>Creates a token source that cancels when the test's own token cancels or after <paramref name="limit"/>.</summary>
	/// <param name="testToken">The token of the running test (<c>TestContext.Current.CancellationToken</c>).</param>
	/// <param name="limit">The longest run; <see langword="null"/> for <see cref="TestLimit"/>.</param>
	/// <returns>The source; the caller disposes it.</returns>
	public static CancellationTokenSource Bound(CancellationToken testToken, TimeSpan? limit = null)
	{
		CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(testToken);
		source.CancelAfter(limit ?? TestLimit);
		return source;
	}
}
