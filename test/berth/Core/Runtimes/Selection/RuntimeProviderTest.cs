namespace GoldBull.Berth.Runtimes.Selection;

/// <summary>
/// What Berth adds to the runtimes of the library: the runtime of a resource, and the reason one cannot be used.
/// </summary>
public sealed class RuntimeProviderTest
{
	/// <summary>
	/// A runtime that a resource names is taken as it is.
	/// </summary>
	[Fact]
	public void NamedRuntimeIsNotSearchedFor()
		=> Assert.Equal("wslc", RuntimeProvider.ResolveName("wslc"));

	/// <summary>
	/// A runtime the host cannot have is unavailable for that reason.
	/// </summary>
	/// <param name="name">The name of the runtime.</param>
	[Theory]
	[InlineData("wslc")]
	[InlineData("wsl")]
	[InlineData("windows")]
	public void WindowsRuntimeIsUnavailableElsewhere(string name)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The runtime can exist on Windows.");

		Assert.IsType<PlatformNotSupportedException>(RuntimeProvider.GetUnavailableReason(name));
	}

	/// <summary>
	/// The test helpers ask the engine of the distribution by its name, which is the one the library gives it.
	/// </summary>
	[Fact]
	public void TestHelpersNameTheDistributionOfTheLibrary()
		=> Assert.Equal(DockerCli.WSL_DISTRIBUTION_NAME, WslDistributionOptions.CreateDefault().Name);
}
