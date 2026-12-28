// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>
/// No contract member can hold a credential, and no record prints device text: a history and a log hold what the records hold and print.
/// </summary>
public sealed class NetConfActivityNoSecretTests
{
	private const string DEVICE_TEXT = "device-text-with-a-secret-value";

	[Fact]
	public void ContractRecords_HaveNoMemberThatCouldHoldACredential()
	{
		// Arrange
		Type[] records = [.. NetConfActivityContracts.Types.Values.Where(static type => !type.IsEnum)];

		// Act
		IReadOnlyList<string> violations = NetConfActivitySecretRules.FindViolations(records);

		// Assert
		Assert.NotEmpty(records);
		Assert.Empty(violations);
	}

	[Fact]
	public void Rule_FindsEveryKindOfMemberThatCouldHoldACredential()
	{
		// Act
		IReadOnlyList<string> violations = NetConfActivitySecretRules.FindViolations([typeof(ProbeRequest)]);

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
			new NetConfGetActivityRequestV1(DEVICE_TEXT),
			new NetConfGetConfigActivityRequestV1(FilterXml: DEVICE_TEXT),
			new NetConfApplyChangeActivityRequestV1(DEVICE_TEXT) { IdempotencyKey = DEVICE_TEXT },
			new NetConfApplyConfirmedActivityRequestV1(DEVICE_TEXT) { IdempotencyKey = DEVICE_TEXT },
			new NetConfConfirmCommitActivityRequestV1(DEVICE_TEXT) { ExpectedConfigXml = DEVICE_TEXT },
			new NetConfGetActivityResultV1(DEVICE_TEXT),
			new NetConfGetConfigActivityResultV1(DEVICE_TEXT),
			new NetConfGetCapabilitiesActivityResultV1 { Capabilities = [DEVICE_TEXT], Modules = [new NetConfActivityModuleV1(DEVICE_TEXT)] },
			new NetConfApplyChangeActivityResultV1(true, true) { PlannedText = DEVICE_TEXT, Warnings = [new NetConfActivityWarningV1(DEVICE_TEXT, DEVICE_TEXT)] },
			new NetConfApplyConfirmedActivityResultV1(true, true, DEVICE_TEXT) { PlannedText = DEVICE_TEXT },
			new NetConfConfirmCommitActivityResultV1(true, true) { Warnings = [new NetConfActivityWarningV1(DEVICE_TEXT, DEVICE_TEXT)] },
			new NetConfDiscardChangesActivityResultV1(true),
			new NetConfCancelCommitActivityRequestV1(DEVICE_TEXT) { CancelledConfigXml = DEVICE_TEXT },
			new NetConfCancelCommitActivityResultV1(true) { Warnings = [new NetConfActivityWarningV1(DEVICE_TEXT, DEVICE_TEXT)] },
			new NetConfApplyWithVerificationInputV1(DEVICE_TEXT) { ExpectedConfigXml = DEVICE_TEXT, IdempotencyKey = DEVICE_TEXT },
			new NetConfActivityWarningV1(DEVICE_TEXT, DEVICE_TEXT),
			new NetConfActivityModuleV1(DEVICE_TEXT, DEVICE_TEXT, DEVICE_TEXT),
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
			new NetConfGetActivityRequestV1(),
			new NetConfGetConfigActivityRequestV1(),
			new NetConfApplyChangeActivityRequestV1(null!),
			new NetConfApplyConfirmedActivityRequestV1(null!),
			new NetConfGetActivityResultV1(),
			new NetConfGetConfigActivityResultV1(),
		];

		// Act
		string[] printed = [.. records.Select(static record => record.ToString()!)];

		// Assert
		Assert.All(printed, static text => Assert.Contains("Length = 0", text, StringComparison.Ordinal));
		Assert.Contains("NameLength = 0", new NetConfActivityModuleV1(null!).ToString(), StringComparison.Ordinal);
		Assert.Contains("MessageLength = 0", new NetConfActivityWarningV1().ToString(), StringComparison.Ordinal);
		Assert.Contains("ExpectedConfigLength = 0", new NetConfConfirmCommitActivityRequestV1("p").ToString(), StringComparison.Ordinal);
		Assert.Contains("PersistIdLength = 0, CancelledConfigLength = 0", new NetConfCancelCommitActivityRequestV1(null!).ToString(), StringComparison.Ordinal);
		Assert.Contains("Warnings = 0", new NetConfCancelCommitActivityResultV1(true) { Warnings = null! }.ToString(), StringComparison.Ordinal);
		Assert.Contains("ConfigLength = 0", new NetConfApplyWithVerificationInputV1(null!).ToString(), StringComparison.Ordinal);
		Assert.Contains("Outcome = Cancelled", new NetConfApplyWithVerificationResultV1(NetConfApplyWithVerificationOutcome.Cancelled).ToString(), StringComparison.Ordinal);
		Assert.Contains("Capabilities = 0, Modules = 0", new NetConfGetCapabilitiesActivityResultV1 { Capabilities = null!, Modules = null! }.ToString(), StringComparison.Ordinal);
		Assert.Contains("Warnings = 0", new NetConfApplyChangeActivityResultV1(true, true) { Warnings = null! }.ToString(), StringComparison.Ordinal);
		Assert.Contains("Warnings = 0", new NetConfApplyConfirmedActivityResultV1(true, true) { Warnings = null! }.ToString(), StringComparison.Ordinal);
		Assert.Contains("Warnings = 0", new NetConfConfirmCommitActivityResultV1(true, true) { Warnings = null! }.ToString(), StringComparison.Ordinal);
		Assert.Contains("Warnings = 0", new NetConfDiscardChangesActivityResultV1(true) { Warnings = null! }.ToString(), StringComparison.Ordinal);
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
