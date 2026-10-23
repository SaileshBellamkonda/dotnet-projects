// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that the pattern cache of a session does not grow with the commands it sends: the pattern that finds the echo of a command is made for that read alone and not kept, while the patterns of the
/// platform stay cached.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionEchoPatternCacheTests
{
	private const int DISTINCT_LINES = 200;

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, CiscoIosScript Device)> OpenIosAsync()
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		return (session, device);
	}

	private static Task<int> CachedPatternsAsync(DeviceSession session) =>
		session.RunDriverAsync((context, _) => ValueTask.FromResult(((SessionContext)context).Patterns.Count), Ct);

	/// <summary>
	/// Verifies that sending many distinct commands, with the echo of each verified, adds no pattern to the cache of the session.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithManyDistinctCommands_DoesNotGrowThePatternCache()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		for (int index = 0; index < DISTINCT_LINES; index++)
		{
			device.ShowOutputs["show n" + index] = ["ok"];
		}

		_ = await session.SendCommandAsync("show n0", null, Ct);
		int afterTheFirst = await CachedPatternsAsync(session);

		// Act
		for (int index = 1; index < DISTINCT_LINES; index++)
		{
			CommandResult result = await session.SendCommandAsync("show n" + index, null, Ct);
			Assert.Equal("ok", result.Output);
		}

		int afterTheLast = await CachedPatternsAsync(session);

		// Assert
		Assert.True(afterTheLast - afterTheFirst <= 2, $"The cache held {afterTheFirst} patterns after the first command and {afterTheLast} after {DISTINCT_LINES}.");
	}

	/// <summary>
	/// Verifies that sending many distinct configuration lines, with the echo of each verified, adds no pattern to the cache of the session.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithManyDistinctLines_DoesNotGrowThePatternCache()
	{
		// Arrange
		(DeviceSession session, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		_ = await session.SendConfigAsync(["description first"], null, Ct);
		int afterTheFirst = await CachedPatternsAsync(session);
		List<string> lines = [.. Enumerable.Range(0, DISTINCT_LINES).Select(static index => "description line " + index)];

		// Act
		ConfigResult result = await session.SendConfigAsync(lines, null, Ct);
		int afterTheLast = await CachedPatternsAsync(session);

		// Assert
		Assert.Equal(DISTINCT_LINES, session.ConfigLinesSent);
		Assert.False(result.ErrorDetected);
		Assert.True(afterTheLast - afterTheFirst <= 2, $"The cache held {afterTheFirst} patterns after the first line and {afterTheLast} after {DISTINCT_LINES} more.");
	}

	/// <summary>
	/// Verifies that the echo that a driver flow reads for a line it wrote (<c>DescriptorFlows.SendLineAsync</c>) adds no pattern to the cache of the session.
	/// </summary>
	[Fact]
	public async Task SendLineAsync_WithManyDistinctLines_DoesNotGrowThePatternCache()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		for (int index = 0; index < DISTINCT_LINES; index++)
		{
			device.ShowOutputs["show f" + index] = ["ok"];
		}

		_ = await session.RunDriverAsync((context, token) => DescriptorFlows.SendLineAsync(context, "show f0", [], null, token), Ct);
		int afterTheFirst = await CachedPatternsAsync(session);

		// Act
		for (int index = 1; index < DISTINCT_LINES; index++)
		{
			int line = index;
			_ = await session.RunDriverAsync((context, token) => DescriptorFlows.SendLineAsync(context, "show f" + line, [], null, token), Ct);
		}

		int afterTheLast = await CachedPatternsAsync(session);

		// Assert
		Assert.True(afterTheLast - afterTheFirst <= 2, $"The cache held {afterTheFirst} patterns after the first line and {afterTheLast} after {DISTINCT_LINES}.");
	}

	/// <summary>
	/// Verifies that the patterns of the platform stay cached: the same prompt pattern is built once however many commands read to it, so the cache is not empty either.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_KeepsThePromptPatternsCached()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		_ = await session.SendCommandAsync("show clock", null, Ct);
		int afterTheFirst = await CachedPatternsAsync(session);
		_ = await session.SendCommandAsync("show clock", null, Ct);
		int afterTheSecond = await CachedPatternsAsync(session);

		// Assert
		Assert.True(afterTheFirst > 0);
		Assert.Equal(afterTheFirst, afterTheSecond);
	}
}
