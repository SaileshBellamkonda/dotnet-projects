#nullable enable

namespace GoldBull.Berth.Testing;

/// <summary>
/// Tells the tests which container runtime a run uses, so that they can skip what it cannot do and ask it what it holds.
/// </summary>
[PublicAPI]
public static class RuntimeUnderTest
{
	/// <summary>
	/// Gets the name of the runtime: the <c>BERTH_RUNTIME</c> environment variable, which the library reads, or else <c>docker</c>.
	/// </summary>
	public static string Name => Environment.GetEnvironmentVariable("BERTH_RUNTIME")?.Trim() is { Length: > 0 } name ? name : "docker";

	/// <summary>
	/// Gets a value indicating whether the runtime is <c>wslc</c>.
	/// </summary>
	public static bool IsWslc => "wslc".Equals(Name, StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Gets a value indicating whether the runtime is <c>wsl</c>.
	/// </summary>
	public static bool IsWsl => "wsl".Equals(Name, StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Gets a value indicating whether the runtime is <c>nerdctl</c>.
	/// </summary>
	public static bool IsNerdctl => "nerdctl".Equals(Name, StringComparison.OrdinalIgnoreCase);
}
