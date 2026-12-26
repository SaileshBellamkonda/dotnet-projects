#nullable enable

namespace GoldBull.Berth.Tests;

/// <summary>
/// Skips a test whose setup needs something the runtime of the run does not have. Call it first in the constructor or in
/// <c>InitializeAsync</c>, before anything starts.
/// </summary>
internal static class RuntimeSkips
{
	public static void IfNoEngineSocket()
		=> Assert.SkipWhen(RuntimeUnderTest.IsWslc, "wslc cannot mount the engine socket, which this test needs.");

	public static void IfNoExtraHosts()
		=> Assert.SkipWhen(RuntimeUnderTest.IsWslc, "wslc cannot add an extra host, which port forwarding needs.");

	public static void IfNoPause()
		=> Assert.SkipWhen(RuntimeUnderTest.IsWslc, "wslc cannot pause a container.");
}
