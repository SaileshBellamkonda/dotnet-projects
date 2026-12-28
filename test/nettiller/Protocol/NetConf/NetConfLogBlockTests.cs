// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using GoldBull.NetTiller.Core.Telemetry;
using GoldBull.NetTiller.Protocol.NetConf.Loopback;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The log-event block of the package: the block and its owner, the pinned events, and that no line holds what a device or a caller sent.</summary>
public sealed class NetConfLogBlockTests : IDisposable
{
	private const BindingFlags LOG_METHOD_FLAGS = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

	private const string TOKEN = "netconf-canary-persist-0123456789";

	// A new message is added here, never edited in place.
	private static readonly (int Id, string Name, LogLevel Level)[] _pinnedEvents =
	[
		(7100, "NetConfLockNotReleased", LogLevel.Warning),
		(7101, "NetConfCleanupFailed", LogLevel.Warning),
		(7102, "NetConfUntrustedServerCertificateAllowed", LogLevel.Warning),
		(7103, "NetConfDeviceTypeUnknown", LogLevel.Warning),
	];

	private readonly NetConfTranscriptFolder _folder = new();

	public void Dispose() => _folder.Dispose();

	private static MethodInfo[] LogMethods() =>
	[
		.. typeof(NetConfLog).Assembly.GetTypes()
			.SelectMany(static type => type.GetMethods(LOG_METHOD_FLAGS))
			.Where(static method => method.GetCustomAttribute<LocalizedLoggerMessageAttribute>() is not null),
	];

	[Fact]
	public void Block_OfThePackage_IsPinnedFreeAndOwnedByTheAssembly()
	{
		Assert.Equal((7100, 7199), (NetConfLog.Block.First, NetConfLog.Block.Last));
		Assert.Equal(NetConfLog.OWNER, typeof(NetConfLog).Assembly.GetName().Name);
		Assert.Empty(LogEventBlocks.Check(NetConfLog.OWNER, NetConfLog.Block));
		Assert.Empty(LogEventRangeValidator.ValidateEventIds([.. LogMethods().Select(static method => method.DeclaringType!).Distinct()], [NetConfLog.Block]));
		Assert.Equal([typeof(NetConfLog)], LogMethods().Select(static method => method.DeclaringType!).Distinct());
	}

	[Fact]
	public void LogMessages_AreExactlyThePinnedEventsAndTakeNoValue()
	{
		LocalizedLoggerMessageAttribute[] messages = [.. LogMethods().Select(static method => method.GetCustomAttribute<LocalizedLoggerMessageAttribute>()!).OrderBy(static attribute => attribute.EventId)];

		Assert.Equal(_pinnedEvents, messages.Select(static attribute => (attribute.EventId, attribute.EventName!, attribute.Level)));
		Assert.All(messages, static attribute => Assert.DoesNotContain('{', attribute.Message!));
	}

	// Everything the package and Core log while a configuration with canaries is read, changed, confirmed and refused.
	[Fact]
	public async Task NoLogLine_HoldsAValueAFilterATokenOrTheTextOfADevice()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using ListLoggerProvider log = new();
		await using NetConfLoopbackConnector connector = new();
		foreach (string datastore in (string[])["running", "candidate"])
		{
			connector.Server.Datastores.Load(datastore, "<system xmlns=\"urn:example\"><name>netconf-canary-value</name></system>");
		}

		await using (ServiceProvider provider = _folder.Provider(connector, log))
		{
			INetConfClient client = provider.GetRequiredService<INetConfClient>();
			_ = await client.GetConfigAsync(
				NetConfTranscriptFolder.Target, NetConfDatastore.Running, new() { Subtree = "<system xmlns=\"urn:example\"><netconf-canary-filter/></system>" }, cancellationToken);
			_ = await client.ApplyConfirmedAsync(
				NetConfTranscriptFolder.Target, new() { ConfigXml = "<system xmlns=\"urn:example\"><name>netconf-canary-new</name></system>", PersistToken = TOKEN }, cancellationToken: cancellationToken);
			connector.Server.SetReply(
				"cancel-commit",
				"<rpc-error xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><error-type>protocol</error-type><error-tag>invalid-value</error-tag><error-severity>error</error-severity>"
				+ "<error-message>netconf-canary-device-text</error-message></rpc-error>");
			DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => client.CancelCommitAsync(NetConfTranscriptFolder.Target, TOKEN, cancellationToken: cancellationToken));

			Assert.DoesNotContain("netconf-canary", failure.ToString(), StringComparison.Ordinal);
		}

		Assert.DoesNotContain(log.Entries, static entry => entry.Message.Contains("netconf-canary", StringComparison.Ordinal));
	}
}
