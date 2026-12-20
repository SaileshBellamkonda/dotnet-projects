// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the endpoint hints are experimental

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the hint that a platform states for RESTCONF: the client takes its port and its encoding where the call names none.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfEndpointHintTests
{
	private const string PATH = "ex:interfaces";

	private const string JSON = "application/yang-data+json";

	private const string XML = "application/yang-data+xml";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static RestConfRequest Read => new() { Path = PATH };

	private static DeviceTarget Target(string? deviceType = null, int? port = null) =>
		new("device.invalid", DeviceType: deviceType) { Port = port, Credentials = new("netops", "restconf-canary-password") };

	private static EndpointHint Hint(int? port = 8443, string? encoding = null, string protocol = "restconf") => new()
	{
		Protocol = protocol,
		Port = port,
		Settings = encoding is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["encoding"] = encoding },
	};

	private static Rig Build(EndpointHint? hint, string platform = "generic")
	{
		RestConfLoopbackServer server = new(TimeProvider.System);
		server.Data.Seed("""{"ex:interfaces":{}}""");
		ServiceCollection services = new();
		_ = services.AddSingleton<RestConfExchangeFactory>((options, time, authentication) => new RestConfHttpExchange(server.CreateHandler(), options, time, authentication));
		_ = services.AddNetTiller(static options => options.DeviceType = "generic")
			.ConfigureDrivers(drivers =>
			{
				if (hint is not null)
				{
					_ = drivers.AddPlatformExtension(platform, new EndpointHintsExtension { Hints = [hint] });
				}
			})
			.UseRestConfProtocol(static options => options.RootPath = "/restconf");
		return new Rig(server, services.BuildServiceProvider());
	}

	/// <summary>
	/// Verifies that a call takes the port of the hint of the platform when the target names none: the platform of the target, or the one that the options name.
	/// </summary>
	/// <param name="deviceType">The device type of the target.</param>
	/// <param name="platform">The platform that states the hint.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(null, "generic")]
	[InlineData("generic", "generic")]
	[InlineData("endpoint_only", "endpoint_only")]
	public async Task ACall_WithoutAPort_TakesThePortOfTheHint(string? deviceType, string platform)
	{
		// Arrange
		await using Rig rig = Build(Hint(), platform);

		// Act
		_ = await rig.Client.GetAsync(Target(deviceType), Read, Token);

		// Assert
		Assert.All(rig.Server.Received, static received => Assert.Equal(8443, received.Address.Port));
		Assert.NotEmpty(rig.Server.Received);
	}

	/// <summary>
	/// Verifies that the port of the target wins, and that a call keeps the default port where no hint applies: none is stated, it is for another protocol, it names no port, or the device type is not registered.
	/// </summary>
	/// <param name="targetPort">The port of the target.</param>
	/// <param name="hintPort">The port of the hint.</param>
	/// <param name="protocol">The protocol of the hint.</param>
	/// <param name="deviceType">The device type of the target.</param>
	/// <param name="expected">The port that the request goes to.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(9443, 8443, "restconf", null, 9443)]
	[InlineData(null, 8443, "acme-api", null, 443)]
	[InlineData(null, null, "restconf", null, 443)]
	[InlineData(null, 8443, "restconf", "acme_unknown", 443)]
	public async Task ACall_WhereTheHintDoesNotApply_KeepsItsPort(int? targetPort, int? hintPort, string protocol, string? deviceType, int expected)
	{
		// Arrange
		await using Rig rig = Build(Hint(hintPort, protocol: protocol));

		// Act
		_ = await rig.Client.GetAsync(Target(deviceType, targetPort), Read, Token);

		// Assert
		Assert.Equal(expected, rig.Server.Received[0].Address.Port);
	}

	/// <summary>
	/// Verifies that a held lease is opened on the port of the hint.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_HoldsALeaseOnThePortOfTheHint()
	{
		// Arrange
		await using Rig rig = Build(Hint());

		// Act
		await using DeviceEndpointLease lease = await rig.Client.OpenAsync(Target(), Token);

		// Assert
		Assert.Equal(8443, lease.Endpoint.Port);
		Assert.All(rig.Server.Received, static received => Assert.Equal(8443, received.Address.Port));
	}

	/// <summary>
	/// Verifies that a request without an encoding takes that of the hint, on a target and on a held lease, and that the encoding of the request wins.
	/// </summary>
	/// <param name="hinted">The value of the setting of the hint.</param>
	/// <param name="requested">The encoding of the request.</param>
	/// <param name="expected">The media type that the client asks for first.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("xml", null, XML)]
	[InlineData("json", null, JSON)]
	[InlineData("yaml", null, JSON)]
	[InlineData("xml", RestConfEncoding.Json, JSON)]
	public async Task ARead_TakesTheEncodingOfTheHint_WhereTheRequestNamesNone(string hinted, RestConfEncoding? requested, string expected)
	{
		// Arrange
		await using Rig rig = Build(Hint(encoding: hinted));
		RestConfRequest request = Read with { Encoding = requested, DryRun = true };

		// Act
		RestConfResponse planned = await rig.Client.GetAsync(Target(), request, Token);
		await using DeviceEndpointLease lease = await rig.Client.OpenAsync(Target(), Token);
		int sent = rig.Server.Received.Count;
		_ = await Record.ExceptionAsync(() => rig.Client.GetAsync(lease, request with { DryRun = false }, Token));

		// Assert
		Assert.Contains($"encoding: {(expected == XML ? "xml" : "json")}", planned.PlannedText, StringComparison.Ordinal);
		Assert.StartsWith(expected, rig.Server.Received[sent].Accept, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the encoding of a body, and that of the values of a YANG Patch, win over the hint: the request has set it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AWrite_KeepsTheEncodingOfItsBody()
	{
		// Arrange
		await using Rig rig = Build(Hint(encoding: "xml"));
		RestConfPayload body = new() { Encoding = RestConfEncoding.Json, Content = """{"ex:interfaces":{}}""" };
		RestConfRequest put = Read with { Body = body, DryRun = true };
		RestConfRequest edits = Read with { Edits = [new() { EditId = "1", Operation = RestConfEditOperation.Merge, Target = "/", Value = body }], DryRun = true };

		// Act
		RestConfResponse putPlan = await rig.Client.PutAsync(Target(), put, Token);
		RestConfResponse editsPlan = await rig.Client.PatchEditsAsync(Target(), edits, Token);
		RestConfResponse deletePlan = await rig.Client.DeleteAsync(Target(), Read with { DryRun = true }, Token);

		// Assert
		Assert.Contains("encoding: json", putPlan.PlannedText, StringComparison.Ordinal);
		Assert.Contains("encoding: json", editsPlan.PlannedText, StringComparison.Ordinal);
		Assert.Contains("encoding: xml", deletePlan.PlannedText, StringComparison.Ordinal);
	}

	private sealed class Rig(RestConfLoopbackServer server, ServiceProvider provider) : IAsyncDisposable
	{
		internal RestConfLoopbackServer Server => server;

		internal IRestConfClient Client => provider.GetRequiredService<IRestConfClient>();

		public ValueTask DisposeAsync() => provider.DisposeAsync();
	}
}
