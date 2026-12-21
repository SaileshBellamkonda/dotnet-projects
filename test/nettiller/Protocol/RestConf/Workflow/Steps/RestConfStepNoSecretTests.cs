// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps;

/// <summary>
/// Tests that no request and no result of the RESTCONF steps can hold a credential: not by the name of a member, not by its type, and not by the text that a record prints when something logs it.
/// </summary>
/// <remarks>
/// <para>
/// The account and every secret of a step come from the options of the credential domain, never from the request, and a request and a result are kept verbatim in the workflow history. The rule is proven on the contract and on probe records
/// that break it, so that a rule that stopped finding anything could not pass: each probe member is found.
/// </para>
/// </remarks>
public sealed class RestConfStepNoSecretTests
{
	private const string DEVICE_TEXT = "device-text-with-a-secret-value";

	/// <summary>
	/// Verifies that no record of the contract, and no record that one embeds, has a member whose name or type could hold a credential or that embeds the record of a fleet device.
	/// </summary>
	[Fact]
	public void ContractRecords_HaveNoMemberThatCouldHoldACredential()
	{
		// Arrange
		Type[] records = [.. RestConfStepContracts.Types.Values.Where(static type => !type.IsEnum)];

		// Act
		IReadOnlyList<string> violations = RestConfStepSecretRules.FindViolations(records);

		// Assert
		Assert.NotEmpty(records);
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies, as the control of the check above, that the rule finds each way a member can hold a credential: a name that says so, a type that says so, the record of a fleet device, a type of the framework that is not a plain one, and a
	/// record that is embedded deeper.
	/// </summary>
	[Fact]
	public void Rule_FindsEveryKindOfMemberThatCouldHoldACredential()
	{
		// Act
		IReadOnlyList<string> violations = RestConfStepSecretRules.FindViolations([typeof(ProbeRequest)]);

		// Assert
		Assert.Equal(
			[
				"ProbeRequest.Password has a name that says it holds a credential",
				"ProbeRequest.BearerToken has a name that says it holds a credential",
				"ProbeRequest.Target embeds DeviceTargetV2",
				"ProbeRequest.Certificate has a name that says it holds a credential",
				"ProbeRequest.Certificate has the type X509Certificate2, which says it holds a credential",
				"ProbeRequest.Headers has the type Dictionary`2, which is not a plain type of the contract",
				"ProbeRequest.Inner.PrivateKey has a name that says it holds a credential",
			],
			violations);
	}

	/// <summary>
	/// Verifies that a request and a result print their status, sizes and flags and never the path, the body, the plan or the location, which are device data that can hold a secret, when something logs the record or puts it in a message.
	/// </summary>
	[Fact]
	public void ToString_OfARequestAndOfAResult_NeverPrintsDeviceText()
	{
		// Arrange
		object[] records =
		[
			new RestConfGetStepRequestV1(DEVICE_TEXT) { Datastore = DEVICE_TEXT },
			new RestConfPutStepRequestV1(DEVICE_TEXT, DEVICE_TEXT) { IfMatch = DEVICE_TEXT, Datastore = DEVICE_TEXT },
			new RestConfPatchStepRequestV1(DEVICE_TEXT, DEVICE_TEXT) { IfMatch = DEVICE_TEXT, Datastore = DEVICE_TEXT },
			new RestConfPostStepRequestV1(DEVICE_TEXT, DEVICE_TEXT) { IfMatch = DEVICE_TEXT, Datastore = DEVICE_TEXT },
			new RestConfDeleteStepRequestV1(DEVICE_TEXT) { IfMatch = DEVICE_TEXT, Datastore = DEVICE_TEXT },
			new RestConfGetStepResultV1(200, true, DEVICE_TEXT, RestConfStepEncoding.Json, DEVICE_TEXT),
			new RestConfPutStepResultV1(200, true, DEVICE_TEXT, DEVICE_TEXT) { Body = DEVICE_TEXT },
			new RestConfPatchStepResultV1(200, true, DEVICE_TEXT, DEVICE_TEXT) { Body = DEVICE_TEXT },
			new RestConfPostStepResultV1(201, true, DEVICE_TEXT, DEVICE_TEXT) { Body = DEVICE_TEXT, Location = DEVICE_TEXT },
			new RestConfDeleteStepResultV1(204, true, DEVICE_TEXT),
			new RestConfGetCapabilitiesStepResultV1 { Capabilities = [DEVICE_TEXT], Modules = [new RestConfStepModuleV1(DEVICE_TEXT)], YangLibraryVersion = DEVICE_TEXT },
		];

		// Act
		string[] printed = [.. records.Select(static record => record.ToString()!)];

		// Assert
		Assert.All(printed, static text => Assert.DoesNotContain("secret", text, StringComparison.OrdinalIgnoreCase));
		Assert.Equal(records.Length, printed.Length);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "A probe for the rule: it is read by reflection and never created.")]
	/// <summary>
	/// Verifies that the description of a record that holds no device text reports a length of zero for each text, and that of a request with no path (as a stored request that lost the member reads) does not fail.
	/// </summary>
	[Fact]
	public void ToString_OfRecordsWithNoDeviceText_ReportsLengthsOfZero()
	{
		// Arrange
		object[] records =
		[
			new RestConfGetStepRequestV1(null!),
			new RestConfPutStepRequestV1(null!, null!),
			new RestConfPatchStepRequestV1(null!, null!),
			new RestConfPostStepRequestV1(null!, null!),
			new RestConfDeleteStepRequestV1(null!),
			new RestConfGetStepResultV1(404, false),
			new RestConfPutStepResultV1(0, false),
			new RestConfPatchStepResultV1(0, false),
			new RestConfPostStepResultV1(0, false),
			new RestConfDeleteStepResultV1(0, false),
			new RestConfGetCapabilitiesStepResultV1 { Capabilities = null!, Modules = null!, Datastores = null! },
		];

		// Act
		string[] printed = [.. records.Select(static record => record.ToString()!)];

		// Assert
		Assert.All(printed.Take(5), static text => Assert.Contains("Length = 0", text, StringComparison.Ordinal));
		Assert.All(printed.Skip(5).Take(5), static text => Assert.Contains("Length = 0", text, StringComparison.Ordinal));
		Assert.Contains("Capabilities = 0, Modules = 0, Datastores = 0", printed[^1], StringComparison.Ordinal);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "A probe for the rule: it is read by reflection and never created.")]
	private sealed record ProbeInner(string PrivateKey);

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "A probe for the rule: it is read by reflection and never created.")]
	private sealed record ProbeRequest(
		string Password,
		string BearerToken,
		DeviceTargetV2 Target,
		System.Security.Cryptography.X509Certificates.X509Certificate2 Certificate,
		Dictionary<string, string> Headers,
		ProbeInner Inner);
}
