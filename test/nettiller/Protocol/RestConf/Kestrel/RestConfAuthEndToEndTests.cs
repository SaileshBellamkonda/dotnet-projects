// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.NetTiller.Protocol.RestConf.Kestrel;
using GoldBull.NetTiller.Protocol.RestConf.Loopback;

using static GoldBull.NetTiller.Protocol.RestConf.RestConfEndToEnd;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of what reaches a real Kestrel service as a credential, and of what the client keeps of it.
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The fixtures and harnesses are disposed by their declarations.")]
public sealed class RestConfAuthEndToEndTests
{
	private static string[] Everything(RestConfContractHarness harness, params Exception?[] failures) =>
		[.. harness.Sinks.LogEntries.Select(static entry => entry.Text), .. failures.Select(static failure => failure?.ToString() ?? string.Empty)];

	/// <summary>
	/// Verifies that a token reaches the service as a bearer credential, and shows nowhere else.
	/// </summary>
	[Fact]
	public async Task ABearerToken_ReachesTheService()
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		await using RestConfContractHarness harness = Harness(options => Pinned(TestCertificates.Pin(fixture.Certificate))(options));
		fixture.Server.Faults.Add(new(RestConfFaultKind.Status, 401));

		Exception? failure = await Record.ExceptionAsync(() => GetAsync(harness, fixture, new() { Token = CANARY_TOKEN }));
		RestConfResponse ok = await GetAsync(harness, fixture, new() { Token = CANARY_TOKEN });

		Assert.Equal(200, ok.StatusCode);
		Assert.All(fixture.Server.Received, static request => Assert.Equal($"Bearer {CANARY_TOKEN}", request.Authorization));
		Assert.IsType<DeviceAuthenticationException>(failure);
		Assert.DoesNotContain(Everything(harness, failure), static text => text.Contains(CANARY_TOKEN, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a user name and a password reach the service as a basic credential, and show nowhere else, in either form.
	/// </summary>
	[Fact]
	public async Task BasicCredentials_ReachTheService()
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		await using RestConfContractHarness harness = Harness(Pinned(TestCertificates.Pin(fixture.Certificate)));
		string form = Convert.ToBase64String(Encoding.UTF8.GetBytes($"netops:{CANARY_PASSWORD}"));
		fixture.Server.Faults.Add(new(RestConfFaultKind.Status, 403));

		Exception? failure = await Record.ExceptionAsync(() => GetAsync(harness, fixture));
		RestConfResponse ok = await GetAsync(harness, fixture);

		Assert.Equal(200, ok.StatusCode);
		Assert.All(fixture.Server.Received, request => Assert.Equal($"Basic {form}", request.Authorization));

		// The refusal is the answer to the read of the data, and not to the discovery of the root, which a configured root does not make.
		DeviceAuthorizationException refused = Assert.IsType<DeviceAuthorizationException>(failure);
		Assert.StartsWith("The device answered the read with status 403", refused.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(Everything(harness, failure), text => text.Contains(CANARY_PASSWORD, StringComparison.Ordinal) || text.Contains(form, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the automatic mode sends a token as a bearer credential and a password as a basic one.
	/// </summary>
	[Fact]
	public async Task TheAutomaticMode_ChoosesByTheCredentials()
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		await using RestConfContractHarness harness = Harness(options =>
		{
			Pinned(TestCertificates.Pin(fixture.Certificate))(options);
			options.AuthenticationMode = RestConfAuthenticationMode.Auto;
		});

		_ = await GetAsync(harness, fixture, new() { Token = CANARY_TOKEN });
		_ = await GetAsync(harness, fixture, new("netops", CANARY_PASSWORD));

		Assert.Equal([$"Bearer {CANARY_TOKEN}", "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"netops:{CANARY_PASSWORD}"))], fixture.Server.Received.Select(static request => request.Authorization));
	}
}
