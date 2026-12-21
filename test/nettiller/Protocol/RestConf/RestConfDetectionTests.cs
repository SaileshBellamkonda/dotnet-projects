// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the detection of the device type from the YANG modules of a device. The module sets are made up here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfDetectionTests
{
	private const string HOST = "device.invalid";

	private const string FALLBACK = "endpoint_only";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static string Library(params string[] modules) =>
		$$$"""{"ietf-yang-library:yang-library":{"module-set":[{"name":"all","module":[{{{string.Join(',', modules.Select(static name => $$"""{"name":"{{name}}","namespace":"urn:{{name}}"}"""))}}}]}]}}""";

	private static RestConfContractHarness Harness(string? library, params (string Module, string DeviceType)[] rows)
	{
		RestConfContractHarness harness = new(options =>
		{
			foreach ((string module, string deviceType) in rows)
			{
				options.DetectionModules[module] = deviceType;
			}
		});
		if (library is not null)
		{
			harness.Server.Data.Seed(library);
		}

		return harness;
	}

	private static Task<DeviceTypeDetectionResult> DetectAsync(RestConfContractHarness harness) => harness.Client.DetectDeviceTypeAsync(harness.Target(HOST), Token);

	private static void FailLibrary(RestConfContractHarness harness, int status) =>
		harness.Server.Faults.Add(RestConfFault.Status(status), static request => request.RequestUri!.AbsolutePath.EndsWith(":yang-library", StringComparison.Ordinal));

	/// <summary>
	/// Verifies that the package ships no row, and that a device with generic modules only is one without a shell.
	/// </summary>
	[Fact]
	public async Task GenericModules_GiveTheShellLessType()
	{
		await using RestConfContractHarness harness = Harness(Library("ietf-interfaces", "ietf-system"));

		DeviceTypeDetectionResult result = await DetectAsync(harness);

		Assert.Empty(new RestConfOptions().DetectionModules);
		Assert.Equal(FALLBACK, result.BestMatch);
		Assert.Equal([new DeviceTypeMatch(FALLBACK, 1)], result.Candidates);
		Assert.Equal(1, result.BestAccuracy);
	}

	/// <summary>
	/// Verifies that a module that the table of the options names gives its device type.
	/// </summary>
	[Fact]
	public async Task AModuleOfTheTable_GivesItsType()
	{
		await using RestConfContractHarness harness = Harness(Library("ietf-interfaces", "acme-system"), ("acme-system", "acme_pdu"), ("other-system", "other_pdu"));

		DeviceTypeDetectionResult result = await DetectAsync(harness);

		Assert.Equal("acme_pdu", result.BestMatch);
		Assert.Equal([new DeviceTypeMatch("acme_pdu", 99)], result.Candidates);
	}

	/// <summary>
	/// Verifies that two types that match are both reported, the one with more modules first, and as a tie.
	/// </summary>
	[Fact]
	public async Task TwoTypesThatMatch_AreATie()
	{
		await using RestConfContractHarness harness = Harness(Library("a", "b", "c"), ("a", "zeta_pdu"), ("b", "beta_pdu"), ("c", "zeta_pdu"));

		DeviceTypeDetectionResult result = await DetectAsync(harness);

		Assert.Equal([new DeviceTypeMatch("zeta_pdu", 99), new DeviceTypeMatch("beta_pdu", 99)], result.Candidates);
		Assert.True(result.IsTie);
		Assert.Equal("zeta_pdu", result.BestMatch);
	}

	/// <summary>
	/// Verifies that a library that cannot be read gives an unknown result and no failure.
	/// </summary>
	/// <param name="status">The status that the device answers for the library.</param>
	[Theory]
	[InlineData(403)]
	[InlineData(404)]
	[InlineData(503)]
	public async Task ALibraryThatCannotBeRead_GivesAnUnknownResult(int status)
	{
		await using RestConfContractHarness harness = Harness(library: null);
		FailLibrary(harness, status);

		DeviceTypeDetectionResult result = await DetectAsync(harness);

		Assert.Null(result.BestMatch);
		Assert.Empty(result.Candidates);
		Assert.Equal(0, result.BestAccuracy);
	}

	/// <summary>
	/// Verifies that an answer that is no library gives an unknown result.
	/// </summary>
	[Fact]
	public async Task AnAnswerOfTheWrongShape_GivesAnUnknownResult()
	{
		await using RestConfContractHarness harness = Harness("""{"ietf-yang-library:yang-library":{"module-set":"canary"}}""");

		Assert.Null((await DetectAsync(harness)).BestMatch);
	}

	/// <summary>
	/// Verifies that an unknown result for a library that could not be read is logged as a warning without text of the device, and a result is not.
	/// </summary>
	/// <param name="status">The status that the device answers for the library.</param>
	[Theory]
	[InlineData(403)]
	[InlineData(404)]
	public async Task AnUnknownResult_IsLoggedAsAWarning(int status)
	{
		await using RestConfContractHarness harness = Harness(library: null);
		_ = await DetectAsync(harness);
		Assert.DoesNotContain(harness.Sinks.LogEntries, static entry => entry.EventId == 7201);
		FailLibrary(harness, status);

		_ = await DetectAsync(harness);

		RecordedLogEntry warning = Assert.Single(harness.Sinks.LogEntries, static entry => entry.EventId == 7201);
		Assert.Equal(LogLevel.Warning, warning.Level);
		Assert.Equal("The YANG library of the device could not be read, so the device type is unknown.", warning.Text);
	}

	/// <summary>
	/// Verifies that detection is one governed read, and gives its slot back.
	/// </summary>
	[Fact]
	public async Task Detection_IsAGovernedRead()
	{
		await using RestConfContractHarness harness = Harness(library: null);

		_ = await DetectAsync(harness);
		_ = await DetectAsync(harness);

		Assert.Contains(harness.Sinks.AuditEvents, static auditEvent => auditEvent.OperationName == "restconf.detect");
		Assert.DoesNotContain(harness.Server.Received, static request => request.Method != "GET");
	}

	/// <summary>
	/// Verifies that a refusal by the policy is a failure and not an unknown result, and that nothing is sent.
	/// </summary>
	[Fact]
	public async Task ARefusalByThePolicy_IsAFailure()
	{
		await using RestConfContractHarness harness = Harness(library: null);
		harness.Sinks.PolicyVerdict = RecordingVerdict.Deny;

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => DetectAsync(harness));

		Assert.Empty(harness.Server.Received);
	}

	/// <summary>
	/// Verifies that a device whose slot is taken is busy, and not unknown.
	/// </summary>
	[Fact]
	public async Task ABusyDevice_IsAFailure()
	{
		await using RestConfContractHarness harness = Harness(library: null);
		await using DeviceEndpointLease lease = await harness.Client.OpenAsync(harness.Target(HOST), Token);

		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => DetectAsync(harness));
	}

	/// <summary>
	/// Verifies that detection goes on when the lease store fails, as the detection of a command-line device does.
	/// </summary>
	[Fact]
	public async Task AFailingLeaseStore_DoesNotStopDetection()
	{
		await using RestConfContractHarness harness = Harness(library: null);
		harness.FailLeaseStore();

		Assert.Equal(FALLBACK, (await DetectAsync(harness)).BestMatch);
	}

	/// <summary>
	/// Verifies that a target that names no device type can be detected.
	/// </summary>
	[Fact]
	public async Task ATargetWithoutADeviceType_IsDetected()
	{
		await using RestConfContractHarness harness = Harness(library: null);

		DeviceTypeDetectionResult result = await harness.Client.DetectDeviceTypeAsync(harness.Target(HOST) with { DeviceType = null }, Token);

		Assert.Equal(FALLBACK, result.BestMatch);
	}

	/// <summary>
	/// Verifies that a row of the table holds a module name and a device type.
	/// </summary>
	/// <param name="module">The module name.</param>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData(" ", "acme_pdu")]
	[InlineData("acme-system", "")]
	[InlineData("acme-system", "Acme PDU")]
	public void ARowThatIsNoModuleAndDeviceType_IsRefused(string module, string deviceType)
	{
		RestConfOptions options = new();
		options.DetectionModules[module] = deviceType;

		ValidateOptionsResult result = new RestConfOptionsValidator().Validate(null, options);

		Assert.True(result.Failed);
	}
}
