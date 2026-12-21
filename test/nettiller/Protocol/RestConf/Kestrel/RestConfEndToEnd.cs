// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.RestConf.Kestrel;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// What the end-to-end tests share: a real client over TCP, and a Kestrel service with some data.
/// </summary>
internal static class RestConfEndToEnd
{
	internal const string CANARY_TOKEN = "restconf-canary-token";

	internal const string CANARY_PASSWORD = "restconf-canary-password";

	internal static CancellationToken Token => TestContext.Current.CancellationToken;

	internal static async Task<RestConfKestrelFixture> StartAsync(RestConfKestrelOptions? options = null)
	{
		RestConfKestrelFixture fixture = await RestConfKestrelFixture.StartAsync(options, Token);
		fixture.Server.Data.Seed("""{"ex:interfaces":{"mtu":1500}}""");
		return fixture;
	}

	/// <summary>A harness whose client speaks real TLS to what it is pointed at.</summary>
	internal static RestConfContractHarness Harness(Action<RestConfOptions>? configure = null) => new(
		options =>
		{
			options.AuthenticationMode = RestConfAuthenticationMode.Auto;
			configure?.Invoke(options);
		},
		overTcp: true,
		oneSlot: false);

	internal static DeviceTarget Target(RestConfContractHarness harness, RestConfKestrelFixture fixture, DeviceCredentials? credentials = null) =>
		harness.Target("127.0.0.1") with { Port = fixture.Port, Credentials = credentials ?? new("netops", CANARY_PASSWORD) };

	internal static Task<RestConfResponse> GetAsync(RestConfContractHarness harness, RestConfKestrelFixture fixture, DeviceCredentials? credentials = null) =>
		harness.Client.GetAsync(Target(harness, fixture, credentials), new() { Path = "ex:interfaces" }, Token);

	/// <summary>An option that pins the certificate of a service, and trusts nothing else.</summary>
	internal static Action<RestConfOptions> Pinned(params string[] pins) => options =>
	{
		options.Tls.TrustMode = RestConfTrustMode.PinnedOnly;
		foreach (string pin in pins)
		{
			options.Tls.ServerCertificatePins.Add(pin);
		}
	};
}
