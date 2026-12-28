// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps;

/// <summary>
/// No contract member can hold a credential, and no record prints device text: a history and a log hold what the records hold and print.
/// </summary>
public sealed class NetConfStepNoSecretTests
{
	private const string DEVICE_TEXT = "device-text-with-a-secret-value";

	[Fact]
	public void ContractRecords_HaveNoMemberThatCouldHoldACredential()
	{
		// Arrange
		Type[] records = [.. NetConfStepContracts.Types.Values.Where(static type => !type.IsEnum)];

		// Act
		IReadOnlyList<string> violations = NetConfStepSecretRules.FindViolations(records);

		// Assert
		Assert.NotEmpty(records);
		Assert.Empty(violations);
	}

	[Fact]
	public void Rule_FindsEveryKindOfMemberThatCouldHoldACredential()
	{
		// Act
		IReadOnlyList<string> violations = NetConfStepSecretRules.FindViolations([typeof(ProbeRequest)]);

		// Assert
		Assert.Equal(
			[
				"ProbeRequest.Password has a name that says it holds a credential",
				"ProbeRequest.PersistToken has a name that says it holds a credential",
				"ProbeRequest.Target embeds DeviceTargetV2",
				"ProbeRequest.Certificate has a name that says it holds a credential",
				"ProbeRequest.Certificate has the type X509Certificate2, which says it holds a credential",
				"ProbeRequest.Headers has the type Dictionary`2, which is not a plain type of the contract",
				"ProbeRequest.Inner.PrivateKey has a name that says it holds a credential",
			],
			violations);
	}

	[Fact]
	public void ToString_OfARequestAndOfAResult_NeverPrintsDeviceTextOrThePersistId()
	{
		// Arrange
		object[] records =
		[
			new NetConfGetStepRequestV1(DEVICE_TEXT),
			new NetConfGetConfigStepRequestV1(FilterXml: DEVICE_TEXT),
			new NetConfApplyChangeStepRequestV1(DEVICE_TEXT) { IdempotencyKey = DEVICE_TEXT },
			new NetConfApplyConfirmedStepRequestV1(DEVICE_TEXT) { IdempotencyKey = DEVICE_TEXT },
			new NetConfConfirmCommitStepRequestV1(DEVICE_TEXT) { ExpectedConfigXml = DEVICE_TEXT },
			new NetConfGetStepResultV1(DEVICE_TEXT),
			new NetConfGetConfigStepResultV1(DEVICE_TEXT),
			new NetConfGetCapabilitiesStepResultV1 { Capabilities = [DEVICE_TEXT], Modules = [new NetConfStepModuleV1(DEVICE_TEXT)] },
			new NetConfApplyChangeStepResultV1(true, true) { PlannedText = DEVICE_TEXT, Warnings = [new NetConfStepWarningV1(DEVICE_TEXT, DEVICE_TEXT)] },
			new NetConfApplyConfirmedStepResultV1(true, true, DEVICE_TEXT) { PlannedText = DEVICE_TEXT },
			new NetConfConfirmCommitStepResultV1(true, true) { Warnings = [new NetConfStepWarningV1(DEVICE_TEXT, DEVICE_TEXT)] },
			new NetConfDiscardChangesStepResultV1(true),
			new NetConfCancelCommitStepRequestV1(DEVICE_TEXT) { CancelledConfigXml = DEVICE_TEXT },
			new NetConfCancelCommitStepResultV1(true) { Warnings = [new NetConfStepWarningV1(DEVICE_TEXT, DEVICE_TEXT)] },
			new NetConfStepWarningV1(DEVICE_TEXT, DEVICE_TEXT),
			new NetConfStepModuleV1(DEVICE_TEXT, DEVICE_TEXT, DEVICE_TEXT),
		];

		// Act
		string[] printed = [.. records.Select(static record => record.ToString()!)];

		// Assert
		Assert.All(printed, static text => Assert.DoesNotContain("secret", text, StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void ToString_OfRecordsWithNoText_ReportsLengthsOfZero()
	{
		// Arrange
		object[] records =
		[
			new NetConfGetStepRequestV1(),
			new NetConfGetConfigStepRequestV1(),
			new NetConfApplyChangeStepRequestV1(null!),
			new NetConfApplyConfirmedStepRequestV1(null!),
			new NetConfGetStepResultV1(),
			new NetConfGetConfigStepResultV1(),
		];

		// Act
		string[] printed = [.. records.Select(static record => record.ToString()!)];

		// Assert
		Assert.All(printed, static text => Assert.Contains("Length = 0", text, StringComparison.Ordinal));
		Assert.Contains("NameLength = 0", new NetConfStepModuleV1(null!).ToString(), StringComparison.Ordinal);
		Assert.Contains("MessageLength = 0", new NetConfStepWarningV1().ToString(), StringComparison.Ordinal);
		Assert.Contains("ExpectedConfigLength = 0", new NetConfConfirmCommitStepRequestV1("p").ToString(), StringComparison.Ordinal);
		Assert.Contains("PersistIdLength = 0, CancelledConfigLength = 0", new NetConfCancelCommitStepRequestV1(null!).ToString(), StringComparison.Ordinal);
		Assert.Contains("Warnings = 0", new NetConfCancelCommitStepResultV1(true) { Warnings = null! }.ToString(), StringComparison.Ordinal);
		Assert.Contains("Capabilities = 0, Modules = 0", new NetConfGetCapabilitiesStepResultV1 { Capabilities = null!, Modules = null! }.ToString(), StringComparison.Ordinal);
		Assert.Contains("Warnings = 0", new NetConfApplyChangeStepResultV1(true, true) { Warnings = null! }.ToString(), StringComparison.Ordinal);
		Assert.Contains("Warnings = 0", new NetConfApplyConfirmedStepResultV1(true, true) { Warnings = null! }.ToString(), StringComparison.Ordinal);
		Assert.Contains("Warnings = 0", new NetConfConfirmCommitStepResultV1(true, true) { Warnings = null! }.ToString(), StringComparison.Ordinal);
		Assert.Contains("Warnings = 0", new NetConfDiscardChangesStepResultV1(true) { Warnings = null! }.ToString(), StringComparison.Ordinal);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "A probe for the rule: it is read by reflection and never created.")]
	private sealed record ProbeInner(string PrivateKey);

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "A probe for the rule: it is read by reflection and never created.")]
	private sealed record ProbeRequest(
		string Password,
		string PersistToken,
		DeviceTargetV2 Target,
		System.Security.Cryptography.X509Certificates.X509Certificate2 Certificate,
		Dictionary<string, string> Headers,
		ProbeInner Inner);
}
