#nullable enable

namespace GoldBull.Berth.Tests;

/// <summary>
/// Skips a test whose setup needs something the runtime of the run does not have. Call it first in the constructor or in
/// <c>InitializeAsync</c>, before anything starts.
/// </summary>
internal static class RuntimeSkips
{
	public static void IfNoEngineSocket()
		=> Assert.SkipWhen(RuntimeUnderTest.IsWslc || RuntimeUnderTest.IsNerdctl, "The runtime has no engine socket to mount, which this test needs.");

	public static void IfNoNetworkAliases()
		=> Assert.SkipWhen(RuntimeUnderTest.IsNerdctl, "nerdctl has no network aliases, which this test needs.");

	public static void IfNoNetworkConnect()
		=> Assert.SkipWhen(RuntimeUnderTest.IsNerdctl, "nerdctl cannot connect a running container to a network.");

	public static void IfNoUserlandProxy()
		=> Assert.SkipWhen(RuntimeUnderTest.IsNerdctl, "nerdctl publishes a port without a proxy, so a port nothing listens on refuses the connection.");

	public static void IfNoNetworkOptions()
		=> Assert.SkipWhen(RuntimeUnderTest.IsNerdctl, "nerdctl does not report the options of a network.");

	public static void IfNoScratchImages()
		=> Assert.SkipWhen(RuntimeUnderTest.IsNerdctl, "nerdctl crashes when it inspects an image without layers.");

	public static void IfNoExtraHosts()
		=> Assert.SkipWhen(RuntimeUnderTest.IsWslc, "wslc cannot add an extra host, which port forwarding needs.");

	public static void IfNoPause()
		=> Assert.SkipWhen(RuntimeUnderTest.IsWslc, "wslc cannot pause a container.");
}
