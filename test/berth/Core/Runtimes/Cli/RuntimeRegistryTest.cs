namespace GoldBull.Berth.Tests.Runtimes.Cli;

/// <summary>
/// Covers the runtime registry and the runtime override.
/// </summary>
public sealed class RuntimeRegistryTest
{
	private readonly CliRunner _runner = new();

	private readonly RuntimeRegistry _registry = new(("docker", _ => new FakeRuntime("docker")), ("wslc", _ => new FakeRuntime("wslc")));

	/// <summary>
	/// The runtimes of Windows are registered under their names, and only a Windows host can create one.
	/// </summary>
	/// <param name="value">The name as it is asked for.</param>
	/// <param name="expected">The name of the runtime.</param>
	[Theory]
	[InlineData("WSLC", "wslc")]
	[InlineData("wsl", "wsl")]
	[InlineData("windows", "windows")]
	public void WindowsRuntimesNeedWindows(string value, string expected)
	{
		Assert.True(RuntimeRegistry.Default.Contains(value));

		if (OperatingSystem.IsWindows())
		{
			Assert.Equal(expected, RuntimeRegistry.Default.Create(value, _runner).Name);
			return;
		}

		PlatformNotSupportedException exception = Assert.Throws<PlatformNotSupportedException>(() => RuntimeRegistry.Default.Create(value, _runner));

		Assert.Equal($"The '{expected}' runtime runs on a Windows host only.", exception.Message);
		Assert.IsType<PlatformNotSupportedException>(RuntimeProvider.GetUnavailableReason(expected));
	}

	/// <summary>
	/// The variable picks a registered runtime, whatever the casing and the surrounding blanks.
	/// </summary>
	/// <param name="value">The value of the variable.</param>
	/// <param name="expected">The name of the picked runtime.</param>
	[Theory]
	[InlineData("docker", "docker")]
	[InlineData(" WSLC ", "wslc")]
	public void VariablePicksTheRuntime(string value, string expected)
	{
		string name = _registry.ResolveName(null, "docker", variable => variable == "GB_BERTH_RUNTIME" ? value : null);

		Assert.Equal(expected, _registry.Create(name, _runner).Name);
	}

	/// <summary>
	/// Without a value nothing is overridden.
	/// </summary>
	/// <param name="value">The value of the variable.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	public void BlankVariableOverridesNothing(string? value)
	{
		Assert.Equal("fallback", _registry.ResolveName(null, "fallback", _ => value));
	}

	/// <summary>
	/// A name that is not registered fails and lists the registered ones, rather than falling back to another runtime.
	/// </summary>
	[Fact]
	public void UnknownNameThrows()
	{
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => _registry.ResolveName(null, "docker", _ => "podman"));

		Assert.Equal("GB_BERTH_RUNTIME names the unknown runtime 'podman'. Registered runtimes: docker, wslc.", exception.Message);
	}

	/// <summary>
	/// A configured runtime is used whatever the variable says.
	/// </summary>
	[Fact]
	public void ConfiguredNameWinsOverTheVariable()
	{
		Assert.Equal("docker", _registry.ResolveName("docker", "fallback", _ => "wslc"));
	}

	/// <summary>
	/// Two registrations of one name, in any casing, throw.
	/// </summary>
	[Fact]
	public void DuplicateNameThrows()
	{
		Assert.Throws<ArgumentException>(() => new RuntimeRegistry(("docker", _ => new FakeRuntime("docker")), ("Docker", _ => new FakeRuntime("Docker"))));
	}

	private sealed class FakeRuntime(string name) : IContainerRuntime
	{
		public string Name => name;

		public RuntimeCapabilities Capabilities => RuntimeCapabilities.None;

		public IRuntimeContainerOperations Containers => throw new NotSupportedException();

		public IRuntimeImageOperations Images => throw new NotSupportedException();

		public IRuntimeNetworkOperations Networks => throw new NotSupportedException();

		public IRuntimeVolumeOperations Volumes => throw new NotSupportedException();

		public IRuntimeSystemOperations System => throw new NotSupportedException();

		public IReadOnlyList<SettingRejection> GetRejectedSettings(GoldBull.Berth.Models.CreateContainerParameters parameters) => throw new NotSupportedException();

		public Uri? EngineEndpoint => null;

		public string GetPublishedPortHost(GoldBull.Berth.Models.ContainerInspectResponse? container) => throw new NotSupportedException();

		public string ToRuntimePath(string hostPath) => throw new NotSupportedException();

		public string ToBindSource(string source) => throw new NotSupportedException();
	}
}
