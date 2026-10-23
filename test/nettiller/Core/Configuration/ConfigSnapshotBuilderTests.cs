// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of how the text a device printed becomes a <see cref="ConfigSnapshot"/>: the hash of the unredacted text, the redaction that repeats until it is stable and then fails closed, and the keyed hash.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigSnapshotBuilderTests
{
	private static readonly byte[] _key = Encoding.ASCII.GetBytes("snapshot-test-key-0123456789abcd");

	/// <summary>Gets the names of the corpus samples, for theory data.</summary>
	public static TheoryData<string> CorpusNames => [.. ConfigRedactorCorpus.Names];

	/// <summary>Gets the lengths around the scan limit of a line, for theory data.</summary>
	public static TheoryData<int> LengthsAroundTheScanLimit => [4080, 4090, 4093, 4094, 4095, 4096, 4097, 4098, 4100, 4110];

	#region The snapshot

	/// <summary>
	/// Verifies what a snapshot carries when redaction is on: the redacted text, the hash of the normalized text as the device printed it, the source, and the device type.
	/// </summary>
	[Fact]
	public void Create_WithRedactionOn_ReturnsTheRedactedTextAndTheHashOfTheOriginal()
	{
		// Arrange
		const string raw = "hostname r1\nusername admin password 0 hunter2\nend";

		// Act
		ConfigSnapshot snapshot = ConfigSnapshotBuilder.Create(raw, ConfigSource.Startup, "cisco_ios", redact: true, secretLinePatterns: null, retrieval: null, HostNormalizer.Instance);

		// Assert
		Assert.Equal("hostname r1\nusername admin password 0 <redacted>\nend", snapshot.Text);
		Assert.Equal(ConfigHash.ComputeNormalized(raw, "cisco_ios", HostNormalizer.Instance), snapshot.Sha256);
		Assert.Equal(ConfigSource.Startup, snapshot.Source);
		Assert.Equal("cisco_ios", snapshot.DeviceType);
		Assert.True(snapshot.IsRedacted);
		Assert.False(snapshot.IsKeyedHash);
	}

	/// <summary>
	/// Verifies that switching redaction off returns the text as it is, and that the redactor is not even asked.
	/// </summary>
	[Fact]
	public void Create_WithRedactionOff_ReturnsTheTextUntouched()
	{
		// Arrange
		const string raw = "username admin password 0 hunter2";
		int calls = 0;

		// Act
		ConfigSnapshot snapshot = ConfigSnapshotBuilder.Create(raw, ConfigSource.Running, "cisco_ios", redact: false, secretLinePatterns: null, retrieval: null, HostNormalizer.Instance, redactor: (text, _) => { calls++; return text; });

		// Assert
		Assert.Equal(raw, snapshot.Text);
		Assert.False(snapshot.IsRedacted);
		Assert.Equal(0, calls);
	}

	/// <summary>
	/// Verifies that the hash does not depend on the redaction: the same device text hashes the same with it on and off, so a rotated secret changes the hash either way.
	/// </summary>
	[Fact]
	public void Create_WithAndWithoutRedaction_ReturnsTheSameHash()
	{
		// Arrange
		const string raw = "hostname r1\nusername admin password 0 hunter2\nend";

		// Act
		ConfigSnapshot redacted = ConfigSnapshotBuilder.Create(raw, ConfigSource.Running, "cisco_ios", redact: true, null, null, HostNormalizer.Instance);
		ConfigSnapshot plain = ConfigSnapshotBuilder.Create(raw, ConfigSource.Running, "cisco_ios", redact: false, null, null, HostNormalizer.Instance);
		ConfigSnapshot rotated = ConfigSnapshotBuilder.Create(raw.Replace("hunter2", "hunter3", StringComparison.Ordinal), ConfigSource.Running, "cisco_ios", redact: true, null, null, HostNormalizer.Instance);

		// Assert
		Assert.Equal(plain.Sha256, redacted.Sha256);
		Assert.NotEqual(redacted.Sha256, rotated.Sha256);
		Assert.Equal(redacted.Text, rotated.Text);
	}

	/// <summary>
	/// Verifies that the additional secret line patterns reach the redactor.
	/// </summary>
	[Fact]
	public void Create_WithASecretLinePattern_MasksWhatThePatternSelects()
	{
		// Arrange
		string[] patterns = [@"^site-token (?<secret>\S+)$"];

		// Act
		ConfigSnapshot snapshot = ConfigSnapshotBuilder.Create("site-token abc123XYZ\nhostname r1", ConfigSource.Running, "generic", redact: true, patterns, retrieval: null, HostNormalizer.Instance);

		// Assert
		Assert.Equal("site-token <redacted>\nhostname r1", snapshot.Text);
	}

	/// <summary>
	/// Verifies that missing arguments are refused.
	/// </summary>
	[Fact]
	public void Create_WithNullTextOrDeviceType_Throws()
	{
		// Arrange / Act / Assert
		Assert.Throws<ArgumentNullException>(() => ConfigSnapshotBuilder.Create(null!, ConfigSource.Running, "cisco_ios", true, null, null, HostNormalizer.Instance));
		Assert.Throws<ArgumentNullException>(() => ConfigSnapshotBuilder.Create("text", ConfigSource.Running, null!, true, null, null, HostNormalizer.Instance));
		Assert.Throws<ArgumentNullException>(() => ConfigSnapshotBuilder.RedactUntilStable(null!, null));
	}

	#endregion

	#region corpora and stability

	/// <summary>
	/// Verifies, for every sample of the corpus, that the snapshot text holds none of its secrets, and that redacting the snapshot text again changes nothing. Fails when the snapshot stops redacting, or
	/// when it returns a text that is not stable.
	/// </summary>
	/// <param name="name">The sample name.</param>
	[Theory]
	[MemberData(nameof(CorpusNames))]
	public void Corpus_EverySecretIsGoneFromTheSnapshotAndTheTextIsStable(string name)
	{
		// Arrange
		ConfigRedactorCorpus.Sample sample = ConfigRedactorCorpus.Get(name);

		// Act
		ConfigSnapshot snapshot = ConfigSnapshotBuilder.Create(sample.Text, ConfigSource.Running, name, redact: true, secretLinePatterns: null, retrieval: null, HostNormalizer.Instance);

		// Assert
		Assert.All(sample.Secrets, secret => Assert.DoesNotContain(secret, snapshot.Text, StringComparison.Ordinal));
		Assert.Equal(snapshot.Text, ConfigRedactor.Redact(snapshot.Text));
		Assert.Equal(ConfigHash.ComputeNormalized(sample.Text, name, HostNormalizer.Instance), snapshot.Sha256);
	}

	/// <summary>
	/// Verifies, for lines of lengths on both sides of the scan limit whose secret is shorter than the mask, that the snapshot text holds no secret and is stable. The mask is longer than the secret, so a line that
	/// is just below the limit before redaction is above it after.
	/// </summary>
	/// <param name="length">The length of the line before redaction.</param>
	[Theory]
	[MemberData(nameof(LengthsAroundTheScanLimit))]
	public void Idempotent_Near4096_TheSnapshotTextIsStableAndHoldsNoSecret(int length)
	{
		// Arrange
		const string tail = " username admin password 0 hunter2";
		string line = "description " + new string('x', length - "description ".Length - tail.Length) + tail;
		Assert.Equal(length, line.Length);

		// Act
		ConfigSnapshot snapshot = ConfigSnapshotBuilder.Create(line + "\nend", ConfigSource.Running, "cisco_ios", redact: true, secretLinePatterns: null, retrieval: null, HostNormalizer.Instance);

		// Assert
		Assert.DoesNotContain("hunter2", snapshot.Text, StringComparison.Ordinal);
		Assert.Equal(snapshot.Text, ConfigRedactor.Redact(snapshot.Text));
		Assert.EndsWith("\nend", snapshot.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a redactor that settles within the passes the snapshot allows gives its last text, and that the number of passes it took does not matter as long as the last one changed nothing.
	/// </summary>
	/// <param name="changingPasses">The number of passes that change the text before one leaves it as it is.</param>
	/// <param name="expectedCalls">The number of times the redactor is asked.</param>
	[Theory]
	[InlineData(0, 1)]
	[InlineData(1, 2)]
	[InlineData(3, 4)]
	public void RedactUntilStable_WhenTheRedactorSettles_ReturnsTheStableText(int changingPasses, int expectedCalls)
	{
		// Arrange
		int calls = 0;

		// Act
		string result = ConfigSnapshotBuilder.RedactUntilStable("start", null, (text, _) => ++calls <= changingPasses ? text + "+" : text);

		// Assert
		Assert.Equal("start" + new string('+', changingPasses), result);
		Assert.Equal(expectedCalls, calls);
	}

	/// <summary>
	/// Verifies that a text that is still being changed after the last pass is not returned: the snapshot fails closed with a fixed message that holds none of the text, classified as not retriable and
	/// as having left the device as it was. Fails when the loop returns the partly redacted text instead of throwing.
	/// </summary>
	[Fact]
	public void RedactUntilStable_WhenTheRedactorNeverSettles_FailsClosedAfterTheLastPass()
	{
		// Arrange
		int calls = 0;

		// Act
		DeviceConfigException failure = Assert.Throws<DeviceConfigException>(() => ConfigSnapshotBuilder.RedactUntilStable("username admin password hunter2", null, (text, _) => { calls++; return text + "x"; }));

		// Assert
		Assert.Equal(ConfigSnapshotBuilder.MAX_REDACTION_PASSES, calls);
		Assert.Equal(ConfigSnapshotBuilder.UNSTABLE_REDACTION_MESSAGE, failure.Message);
		Assert.False(failure.IsRetriable);
		Assert.Equal(NetTillerFailureKind.Unknown, failure.FailureKind);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies, for the redaction: the failure of a text that never settles carries a fixed message, and nothing of the text the device printed is in the message, the rendered form or the data of the exception.
	/// </summary>
	[Fact]
	public void RedactionFailure_NoDeviceText()
	{
		// Arrange
		const string SECRET = "hunter2-device-secret";

		// Act
		DeviceConfigException failure = Assert.Throws<DeviceConfigException>(() => ConfigSnapshotBuilder.RedactUntilStable($"username admin password {SECRET}", null, static (text, _) => text + "x"));

		// Assert
		Assert.DoesNotContain(SECRET, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("username admin", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, string.Join(' ', failure.Data.Values.Cast<object?>().Select(static value => value?.ToString())), StringComparison.Ordinal);
	}

	#endregion

	#region the keyed hash

	/// <summary>
	/// Verifies that a snapshot asked for a keyed hash carries the HMAC of the normalized unredacted text, says so, and carries no plain digest.
	/// </summary>
	[Fact]
	public void KeyedHash_OnTheSnapshot_IsTheHmacOfTheUnredactedTextAndIsFlagged()
	{
		// Arrange
		const string raw = "hostname r1\nusername admin password 0 hunter2\nend";
		ConfigRetrievalOptions options = new() { KeyedHash = true, HashKey = _key };

		// Act
		ConfigSnapshot snapshot = ConfigSnapshotBuilder.Create(raw, ConfigSource.Running, "cisco_ios", redact: true, secretLinePatterns: null, options, HostNormalizer.Instance);

		// Assert
		Assert.True(snapshot.IsKeyedHash);
		Assert.Equal(ConfigHash.ComputeKeyedNormalized(raw, _key, "cisco_ios", HostNormalizer.Instance), snapshot.Sha256);
		Assert.NotEqual(ConfigHash.ComputeNormalized(raw, "cisco_ios", HostNormalizer.Instance), snapshot.Sha256);
		Assert.DoesNotContain("hunter2", snapshot.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the keyed hash of a device text is stable, changes with the key, and changes when a secret in the text changes, so drift is still found.
	/// </summary>
	[Fact]
	public void KeyedHash_OnTheSnapshot_DependsOnTheKeyAndOnTheSecret()
	{
		// Arrange
		const string raw = "username admin password 0 hunter2";
		byte[] otherKey = [.. _key];
		otherKey[^1] ^= 0x01;

		// Act
		ConfigSnapshot first = ConfigSnapshotBuilder.Create(raw, ConfigSource.Running, "generic", true, null, new ConfigRetrievalOptions { KeyedHash = true, HashKey = _key }, HostNormalizer.Instance);
		ConfigSnapshot again = ConfigSnapshotBuilder.Create(raw, ConfigSource.Running, "generic", true, null, new ConfigRetrievalOptions { KeyedHash = true, HashKey = _key }, HostNormalizer.Instance);
		ConfigSnapshot underOtherKey = ConfigSnapshotBuilder.Create(raw, ConfigSource.Running, "generic", true, null, new ConfigRetrievalOptions { KeyedHash = true, HashKey = otherKey }, HostNormalizer.Instance);
		ConfigSnapshot rotated = ConfigSnapshotBuilder.Create(raw.Replace("hunter2", "hunter3", StringComparison.Ordinal), ConfigSource.Running, "generic", true, null, new ConfigRetrievalOptions { KeyedHash = true, HashKey = _key }, HostNormalizer.Instance);

		// Assert
		Assert.Equal(first.Sha256, again.Sha256);
		Assert.NotEqual(first.Sha256, underOtherKey.Sha256);
		Assert.NotEqual(first.Sha256, rotated.Sha256);
	}

	/// <summary>
	/// Verifies that a keyed hash without a usable key, and a key without the keyed hash, are refused with a fixed message that holds no byte of the key, and that nothing is built.
	/// </summary>
	/// <param name="keyed">Whether the keyed hash is switched on.</param>
	/// <param name="keyLength">The length of the key.</param>
	/// <param name="parameter">The parameter the failure names.</param>
	[Theory]
	[InlineData(true, 0, "key")]
	[InlineData(true, 15, "key")]
	[InlineData(false, 32, "HashKey")]
	public void KeyedHash_WithAnUnusableKeyConfiguration_ThrowsAFixedMessageWithoutTheKey(bool keyed, int keyLength, string parameter)
	{
		// Arrange
		byte[] key = [.. Enumerable.Repeat((byte)'Q', keyLength)];
		ConfigRetrievalOptions options = new() { KeyedHash = keyed, HashKey = key };

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => ConfigSnapshotBuilder.Create("text", ConfigSource.Running, "generic", true, null, options, HostNormalizer.Instance));

		// Assert
		Assert.Equal(parameter, failure.ParamName);
		Assert.DoesNotContain("QQQQ", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the options never print the key, in their text or in the text of a snapshot made with them.
	/// </summary>
	[Fact]
	public void KeyedHash_TheOptionsAndTheSnapshotNeverPrintTheKey()
	{
		// Arrange
		ConfigRetrievalOptions options = new() { Command = "show running-config", KeyedHash = true, HashKey = _key };

		// Act
		string optionsText = options.ToString();
		string snapshotText = ConfigSnapshotBuilder.Create("hostname r1", ConfigSource.Running, "cisco_ios", true, null, options, HostNormalizer.Instance).ToString();

		// Assert
		Assert.DoesNotContain(Encoding.ASCII.GetString(_key), optionsText, StringComparison.Ordinal);
		Assert.DoesNotContain(Convert.ToBase64String(_key), optionsText, StringComparison.Ordinal);
		Assert.DoesNotContain(Encoding.ASCII.GetString(_key), snapshotText, StringComparison.Ordinal);
		Assert.Contains("KeyedHash = True", optionsText, StringComparison.Ordinal);
		Assert.Contains("IsKeyedHash = True", snapshotText, StringComparison.Ordinal);
	}

	#endregion

	#region The pre-flight

	/// <summary>
	/// Verifies that a platform with no command of its own for the source is refused before anything is opened, with a message that names the option that fixes it and the device type, and that the caller's command lifts the refusal.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="source">The configuration to read.</param>
	[Theory]
	[InlineData("linux", ConfigSource.Running)]
	[InlineData("generic", ConfigSource.Running)]
	[InlineData("juniper_junos", ConfigSource.Startup)]
	[InlineData("cisco_xr", ConfigSource.Startup)]
	public void ThrowIfNotRetrievable_WhenThePlatformHasNoCommandForTheSource_ThrowsUnlessTheCallerNamesOne(string deviceType, ConfigSource source)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => ConfigRetrievalPreflight.ThrowIfNotRetrievable(driver, deviceType, source, options: null));
		ConfigRetrievalPreflight.ThrowIfNotRetrievable(driver, deviceType, source, new ConfigRetrievalOptions { Command = "cat /etc/hostname" });

		// Assert
		Assert.Contains("ConfigRetrievalOptions.Command", failure.Message, StringComparison.Ordinal);
		Assert.Contains($"'{deviceType}'", failure.Message, StringComparison.Ordinal);
		Assert.Contains(source.ToString(), failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a platform that has a command for the source passes.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="source">The configuration to read.</param>
	[Theory]
	[InlineData("cisco_ios", ConfigSource.Running)]
	[InlineData("cisco_ios", ConfigSource.Startup)]
	[InlineData("vyos", ConfigSource.Running)]
	[InlineData("nokia_srl", ConfigSource.Running)]
	public void ThrowIfNotRetrievable_WhenThePlatformHasTheCommand_Passes(string deviceType, ConfigSource source)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		Exception? failure = Record.Exception(() => ConfigRetrievalPreflight.ThrowIfNotRetrievable(driver, deviceType, source, options: null));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a keyed hash with no key fails in the pre-flight, before the command check.
	/// </summary>
	[Fact]
	public void ThrowIfNotRetrievable_WithAKeyedHashAndNoKey_ThrowsAnArgumentException()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("linux");

		// Act / Assert
		Assert.Throws<ArgumentException>(() => ConfigRetrievalPreflight.ThrowIfNotRetrievable(driver, "linux", ConfigSource.Running, new ConfigRetrievalOptions { KeyedHash = true }));
	}

	/// <summary>
	/// Verifies that missing arguments are refused.
	/// </summary>
	[Fact]
	public void ThrowIfNotRetrievable_WithNullArguments_Throws()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("linux");

		// Act / Assert
		Assert.Throws<ArgumentNullException>(() => ConfigRetrievalPreflight.ThrowIfNotRetrievable(null!, "linux", ConfigSource.Running, null));
		Assert.Throws<ArgumentNullException>(() => ConfigRetrievalPreflight.ThrowIfNotRetrievable(driver, null!, ConfigSource.Running, null));
	}

	#endregion
}
