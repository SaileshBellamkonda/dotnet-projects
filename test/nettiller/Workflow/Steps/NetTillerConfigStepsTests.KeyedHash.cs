// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerConfigStepsTests
{
	#region Keyed hash

	// 32 bytes, base64: what a worker configures. The bytes are what the hash is made with.
	private static readonly byte[] _hashKey = [.. Enumerable.Range(1, 32).Select(static value => (byte)value)];
	private static readonly string _hashKeyText = Convert.ToBase64String(_hashKey);

	private static NetTillerStepOptions WithHashKey() => TestHarness.StepOptions(options => options.ConfigHashKey = _hashKeyText);

	/// <summary>
	/// Verifies that a read that asks for the keyed hash returns the HMAC-SHA256 of the normalized text under the key the worker holds, not the plain SHA-256, and says that the hash is keyed.
	/// </summary>
	[Fact]
	public async Task GetConfigV2Async_KeyedHashWithAConfiguredKey_ReturnsTheKeyedHash()
	{
		// Arrange
		const string CONFIG = "hostname r1\r\nend\r\n";
		FakeNetTillerClient client = new() { OnGetConfig = (_, _) => Task.FromResult(CONFIG) };
		NetTillerStepOptions options = WithHashKey();
		NetTillerConfigSteps steps = TestHarness.Configs(client, options);

		// Act
		DeviceConfigSnapshotV2 snapshot = await steps.GetConfigV2Async(new DeviceGetConfigRequestV2 { KeyedHash = true }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(ConfigHash.ComputeKeyedNormalized(CONFIG, _hashKey, "cisco_ios", _normalizer), snapshot.Sha256);
		Assert.NotEqual(ConfigHash.ComputeNormalized(CONFIG, "cisco_ios", _normalizer), snapshot.Sha256);
		Assert.True(snapshot.KeyedHash);
		ConfigRetrievalOptions sent = Assert.Single(client.ConfigReadOptions);
		Assert.True(sent.KeyedHash);
	}

	/// <summary>
	/// Verifies that a read that does not ask for the keyed hash returns the plain hash even when the worker holds a key, and says that it is not keyed.
	/// </summary>
	[Fact]
	public async Task GetConfigV2Async_WithoutKeyedHashAndAConfiguredKey_ReturnsThePlainHash()
	{
		// Arrange
		const string CONFIG = "hostname r1\r\nend\r\n";
		FakeNetTillerClient client = new() { OnGetConfig = (_, _) => Task.FromResult(CONFIG) };
		NetTillerStepOptions options = WithHashKey();
		NetTillerConfigSteps steps = TestHarness.Configs(client, options);

		// Act
		DeviceConfigSnapshotV2 snapshot = await steps.GetConfigV2Async(new DeviceGetConfigRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(ConfigHash.ComputeNormalized(CONFIG, "cisco_ios", _normalizer), snapshot.Sha256);
		Assert.False(snapshot.KeyedHash);
		Assert.Empty(client.ConfigReadOptions);
	}

	/// <summary>
	/// Verifies that a read that asks for the keyed hash on a worker without a key fails before the device is contacted, with the code <c>Unsupported</c> and a message that names the missing option.
	/// </summary>
	[Fact]
	public async Task GetConfigV2Async_KeyedHashWithoutAConfiguredKey_FailsBeforeAnyDeviceIo()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnGetConfig = (_, _) => Task.FromResult("hostname r1") };
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.GetConfigV2Async(new DeviceGetConfigRequestV2 { KeyedHash = true }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(NetTillerStepOptions.ConfigHashKey), failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.ConfigReads);
		Assert.Empty(client.Commands);
	}

	/// <summary>
	/// Verifies that the key appears in nothing the step returns or raises: not in the snapshot it serializes to, not in the message of a refusal, and not in the text of a configuration that happens to print it,
	/// which the scrubber of the worker removes like any other secret.
	/// </summary>
	[Fact]
	public async Task GetConfigV2Async_KeyedHash_NeverReturnsOrRaisesTheKey()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnGetConfig = (_, _) => Task.FromResult($"hostname r1\r\nbanner {_hashKeyText}\r\nend\r\n") };
		NetTillerStepOptions options = WithHashKey();
		NetTillerConfigSteps steps = TestHarness.Configs(client, options);
		FakeNetTillerClient failing = new() { OnGetConfig = (_, _) => throw new InvalidOperationException($"the device printed {_hashKeyText}") };
		NetTillerConfigSteps failingSteps = TestHarness.Configs(failing, options);

		// Act
		DeviceConfigSnapshotV2 snapshot = await steps.GetConfigV2Async(new DeviceGetConfigRequestV2 { KeyedHash = true }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException failure = await ThrowsFailureAsync(() => failingSteps.GetConfigV2Async(new DeviceGetConfigRequestV2 { KeyedHash = true }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.DoesNotContain(_hashKeyText, System.Text.Json.JsonSerializer.Serialize(snapshot), StringComparison.Ordinal);
		Assert.DoesNotContain(_hashKeyText, snapshot.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(_hashKeyText, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(Convert.ToHexString(_hashKey), snapshot.Sha256 + failure.Message, StringComparison.OrdinalIgnoreCase);
	}

	#endregion
}
