// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Arithmetic on <see cref="TimeSpan"/> values that the reads and the waits of a session share.
/// </summary>
internal static class TimeSpanMath
{
	/// <summary>Returns the shorter of two times.</summary>
	/// <param name="first">The first time.</param>
	/// <param name="second">The second time.</param>
	/// <returns>The smaller of <paramref name="first"/> and <paramref name="second"/>; when they are equal, that time.</returns>
	/// <remarks>
	/// The times are compared as numbers and nothing is added to the rule: a time of zero or less is shorter than any positive time, and that includes <see cref="Timeout.InfiniteTimeSpan"/>, which is minus one
	/// millisecond. A caller that gives zero or the infinite time a meaning of its own (no limit, no wait) decides that before it calls this method.
	/// </remarks>
	internal static TimeSpan Min(TimeSpan first, TimeSpan second) => first <= second ? first : second;
}
