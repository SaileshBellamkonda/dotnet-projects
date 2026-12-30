namespace GoldBull.ContainerRuntimes.Selection;

/// <summary>
/// The choice of a runtime by the capabilities it must have, with fake runtimes.
/// </summary>
public sealed class CapabilitySelectionTest
{
	private readonly List<string> _probed = [];

	/// <summary>
	/// The candidates of the host are asked in order, and the first that works is chosen.
	/// </summary>
	/// <param name="isWindows">Whether the host is Windows.</param>
	/// <param name="working">The runtimes whose engine answers.</param>
	/// <param name="expected">The chosen runtime.</param>
	/// <param name="probed">The runtimes asked.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData(false, "docker nerdctl", "docker", "docker")]
	[InlineData(false, "nerdctl", "nerdctl", "docker nerdctl")]
	[InlineData(true, "wslc wsl", "wslc", "wslc")]
	[InlineData(true, "wsl", "wsl", "wslc wsl")]
	public async Task FirstWorkingCandidateIsChosen(bool isWindows, string working, string expected, string probed)
	{
		ArgumentNullException.ThrowIfNull(probed);

		IContainerRuntime runtime = await Selection(isWindows, working).SelectAsync(RuntimeCapabilities.None, null, TestContext.Current.CancellationToken);

		Assert.Equal(expected, runtime.Name);
		Assert.Equal(probed.Split(' '), _probed);
	}

	/// <summary>
	/// A candidate that lacks a required capability is skipped without being asked.
	/// </summary>
	/// <param name="isWindows">Whether the host is Windows.</param>
	/// <param name="required">The required capability.</param>
	/// <param name="expected">The chosen runtime.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData(true, nameof(RuntimeCapabilities.Privileged), "wsl")]
	[InlineData(false, nameof(RuntimeCapabilities.NetworksAtCreationOnly), "nerdctl")]
	public async Task CandidateWithoutTheCapabilityIsSkipped(bool isWindows, string required, string expected)
	{
		IContainerRuntime runtime = await Selection(isWindows, "docker nerdctl wslc wsl")
			.SelectAsync(Enum.Parse<RuntimeCapabilities>(required), null, TestContext.Current.CancellationToken);

		Assert.Equal(expected, runtime.Name);
		Assert.Equal([expected], _probed);
	}

	/// <summary>
	/// The failure names why each candidate was passed over.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task NoCandidateFailsAndSaysWhy()
	{
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => Selection(isWindows: true, string.Empty).SelectAsync(RuntimeCapabilities.Pause, null, TestContext.Current.CancellationToken));

		Assert.Contains("wslc: lacks Pause; wsl: not here", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// A named runtime, by the caller or by the variable, is returned without being asked, the caller's name first.
	/// </summary>
	/// <param name="name">The name the caller gives.</param>
	/// <param name="variable">The value of <c>GB_BERTH_RUNTIME</c>.</param>
	/// <param name="expected">The chosen runtime.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("wsl", "nerdctl", "wsl")]
	[InlineData(null, "nerdctl", "nerdctl")]
	public async Task NamedRuntimeWins(string? name, string variable, string expected)
	{
		IContainerRuntime runtime = await Selection(isWindows: false, string.Empty, variable)
			.SelectAsync(RuntimeCapabilities.Pause, name, TestContext.Current.CancellationToken);

		Assert.Equal(expected, runtime.Name);
		Assert.Empty(_probed);
	}

	/// <summary>
	/// A named runtime that lacks a required capability fails, and no other is taken in its place.
	/// </summary>
	/// <param name="name">The name the caller gives.</param>
	/// <param name="variable">The value of <c>GB_BERTH_RUNTIME</c>.</param>
	/// <param name="message">The expected message.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("wslc", null, "The 'wslc' runtime lacks the required capabilities: Privileged.")]
	[InlineData(null, "wslc", "The 'wslc' runtime, which GB_BERTH_RUNTIME names, lacks the required capabilities: Privileged.")]
	public async Task NamedRuntimeWithoutTheCapabilityFails(string? name, string? variable, string message)
	{
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => Selection(isWindows: true, "wsl", variable).SelectAsync(RuntimeCapabilities.Privileged, name, TestContext.Current.CancellationToken));

		Assert.Equal(message, exception.Message);
		Assert.Empty(_probed);
	}

	private CapabilitySelection Selection(bool isWindows, string working, string? variable = null)
	{
		Dictionary<string, FakeRuntime> runtimes = new[]
		{
			new FakeRuntime("docker", RuntimeCapabilities.Pause | RuntimeCapabilities.Privileged),
			new FakeRuntime("nerdctl", RuntimeCapabilities.Pause | RuntimeCapabilities.NetworksAtCreationOnly),
			new FakeRuntime("wslc", RuntimeCapabilities.None),
			new FakeRuntime("wsl", RuntimeCapabilities.Pause | RuntimeCapabilities.Privileged),
		}.ToDictionary(static runtime => runtime.Name, StringComparer.Ordinal);

		return new CapabilitySelection(
			isWindows,
			new RuntimeRegistry([.. runtimes.Values.Select(static runtime => (runtime.Name, (Func<ICliRunner, IContainerRuntime>)(_ => runtime)))]),
			name => runtimes[name],
			(runtime, _) =>
			{
				_probed.Add(runtime.Name);
				return Task.FromResult<Exception?>(working.Split(' ').Contains(runtime.Name) ? null : new InvalidOperationException("not here"));
			},
			_ => variable,
			NullLogger.Instance);
	}

	private sealed class FakeRuntime(string name, RuntimeCapabilities capabilities) : IContainerRuntime
	{
		public string Name => name;

		public RuntimeCapabilities Capabilities => capabilities;

		public Uri? EngineEndpoint => null;

		public IRuntimeContainerOperations Containers => throw new NotSupportedException();

		public IRuntimeImageOperations Images => throw new NotSupportedException();

		public IRuntimeNetworkOperations Networks => throw new NotSupportedException();

		public IRuntimeVolumeOperations Volumes => throw new NotSupportedException();

		public IRuntimeSystemOperations System => throw new NotSupportedException();

		public IReadOnlyList<SettingRejection> GetRejectedSettings(CreateContainerParameters parameters) => [];

		public string GetPublishedPortHost(ContainerInspectResponse? container) => "127.0.0.1";

		public string ToRuntimePath(string hostPath) => hostPath;

		public string ToBindSource(string source) => source;
	}
}
