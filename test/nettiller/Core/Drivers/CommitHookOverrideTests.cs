// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of a driver that overrides the commit hook: the session hands it the request with the comment and the timeout, and reports the commit it did.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommitHookOverrideTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a driver that overrides only the commit hook is used when the session commits with a commit timeout: the hook receives the request with the comment and the timeout, and
	/// the send reports the commit.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithACustomDriverThatOverridesTheCommitHook_HandsItTheRequest()
	{
		// Arrange
		HookOverridingDriver driver = new();
		DeviceDriverRegistry registry = AllDrivers.Registry.ToBuilder().Add("hook_override", () => driver).Build();
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("hook_override", _time, driverRegistry: registry));

		// Act
		ConfigResult result = await session.SendConfigAsync(["set system time-zone UTC"], new ConfigOptions { CommitAfter = true, CommitTimeout = TimeSpan.FromSeconds(10) }, Ct);

		// Assert
		Assert.True(result.Committed);
		CommitRequest request = Assert.Single(driver.Requests);
		Assert.Equal(TimeSpan.FromSeconds(10), request.Timeout);
		Assert.Empty(device.Commits);
	}

	private sealed class HookOverridingDriver() : DeviceDriver(VyosShell.Descriptor with { Name = "hook_override", Aliases = [] })
	{
		public List<CommitRequest> Requests { get; } = [];

		protected internal override ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken)
		{
			Requests.Add(request);
			return ValueTask.FromResult(string.Empty);
		}
	}
}
