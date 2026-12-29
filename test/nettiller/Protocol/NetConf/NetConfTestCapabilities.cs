// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>What the tests of the writes share.</summary>
internal static class NetConfTestCapabilities
{
	public const string OLD = "<system xmlns=\"urn:example\"><name>old</name></system>";

	public const string CHANGE = "<system xmlns=\"urn:example\"><name>new</name></system>";

	public static NetConfCapabilities Of(params string[] names) =>
		NetConfCapabilities.From(["urn:ietf:params:netconf:base:1.1", .. names.Select(static name => "urn:ietf:params:netconf:capability:" + name)], 1);

	public static NetConfLoopbackConnector Connector(params string[] capabilities)
	{
		NetConfLoopbackConnector connector = capabilities.Length == 0 ? new() : new(["base:1.1", .. capabilities]);
		foreach (string store in new[] { "running", "candidate", "startup" })
		{
			connector.Server.Datastores.Load(store, OLD);
		}

		return connector;
	}

	public static async Task<NetConfSession> OpenAsync(NetConfLoopbackConnector connector, TimeProvider? time = null) =>
		await NetConfSession.OpenAsync(await connector.ConnectAsync(null!, TestContext.Current.CancellationToken), new(), time ?? TimeProvider.System, TestContext.Current.CancellationToken);

	/// <summary>Moves the clock only while the task stands still, so that no deadline passes over a reply that is on its way.</summary>
	public static async Task AdvanceWhileStalledAsync(ManualTimeProvider time, Task task)
	{
		for (int step = 0; step < 1000 && await Task.WhenAny(task, Task.Delay(TimeSpan.FromMilliseconds(25))) != task; step++)
		{
			time.Advance(TimeSpan.FromSeconds(5));
		}

		Assert.True(task.IsCompleted);
	}

	/// <summary>The local names of the operations the server got, in order.</summary>
	public static string[] Operations(NetConfLoopbackServer server) =>
		[.. server.Log.Where(static entry => entry.FromClient && entry.Text.Contains("<rpc ", StringComparison.Ordinal))
			.Select(static entry => XElement.Parse(entry.Text).Elements().First().Name.LocalName)];
}
