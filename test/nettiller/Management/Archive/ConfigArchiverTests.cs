// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Tests of <see cref="ConfigArchiver"/> over a scripted client. The expectations are the capture rules of the package: only redacted, normalized text is stored; unredacted or empty text and a
/// device type without redaction are refused; the versions are kept under the given key, else the device key, else the name; and the device is only read.
/// The reads that are cut off are tested over the real client, in the other file of this class.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ConfigArchiverTests
{
	// The trailing spaces and the empty lines are what normalization removes; the clock line is removed by the pattern of the normalizer below, which stands for a rule of the container.
	private const string CONFIGURATION = "hostname edge-1   \r\n\r\n\r\nntp clock-period 17179860\r\nsnmp-server community Branch-Read-7 RO\r\ninterface GigabitEthernet0/1\r\n description uplink\r\n";

	private const string SECRET = "Branch-Read-7";

	// A RouterOS export. No built-in rule masks the value of shared-code, which the tests assert before they rely on it.
	private const string UNCOVERED_CONFIGURATION = "/system identity\r\nset name=edge-2\r\n/radius\r\nadd address=192.0.2.10 shared-code=Branch-Code-1\r\n";

	private const string UNCOVERED_SECRET = "Branch-Code-1";

	private static readonly byte[] _hashKey = [.. Enumerable.Range(1, 32).Select(static value => (byte)value)];

	private readonly ScriptedNetTillerClient _client = new() { Configuration = CONFIGURATION };

	private readonly RecordingConfigArchiveStore _store = new();

	private readonly ConfigNormalizer _normalizer = new(NormalizerOptions());

	private readonly ConfigArchiveOptions _options = new();

	private readonly FixedTimeProvider _time = new(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));

	private readonly RecordingLogger<ConfigArchiver> _logger = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task CaptureAsync_OfARunningConfiguration_StoresTheRedactedTextNormalized()
	{
		// Arrange
		string redacted = ConfigRedactor.Redact(CONFIGURATION);
		string expected = _normalizer.Normalize(redacted, "cisco_ios");
		Assert.DoesNotContain(SECRET, redacted, StringComparison.Ordinal);
		Assert.NotEqual(redacted, expected);
		ConfigArchiver archiver = NewArchiver();

		// Act
		ConfigArchiveAddResult result = await archiver.CaptureAsync(_client, Target("cisco_ios"), cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigArchiveAddStatus.Added, result.Status);
		Assert.Equal("1", result.VersionId);
		ConfigArchiveEntry entry = Assert.Single(_store.Added);
		Assert.Equal(expected, entry.Text);
		Assert.Equal("cmdb-100", entry.DeviceKey);
		Assert.Equal("edge-1", entry.Name);
		Assert.Equal(ConfigSource.Running, entry.Source);
		Assert.Equal("cisco_ios", entry.DeviceType);
		Assert.Equal(ConfigHash.ComputeNormalized(CONFIGURATION, "cisco_ios", new ConfigNormalizer()), entry.Sha256);
		Assert.False(entry.IsKeyedHash);
		Assert.Equal(_time.GetUtcNow(), entry.CapturedAt);
		Assert.Equal("netops", entry.Actor);
	}

	[Fact]
	public async Task CaptureAsync_OfTheStartupConfiguration_StoresItsSource()
	{
		// Arrange
		ConfigArchiver archiver = NewArchiver();

		// Act
		_ = await archiver.CaptureAsync(_client, Target("cisco_ios"), ConfigSource.Startup, cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigSource.Startup, Assert.Single(_store.Added).Source);
	}

	[Fact]
	public async Task CaptureAsync_OfADevice_OnlyReadsItsConfiguration()
	{
		// Arrange
		ConfigArchiver archiver = NewArchiver();

		// Act
		_ = await archiver.CaptureAsync(_client, Target("cisco_ios"), cancellationToken: Ct);

		// Assert
		Assert.Equal([nameof(INetTillerClient.GetConfigAsync)], _client.Calls);
	}

	[Fact]
	public async Task CaptureAsync_WithAHashKey_StoresTheKeyedHash()
	{
		// Arrange
		_options.HashKey = _hashKey;
		ConfigArchiver archiver = NewArchiver();

		// Act
		_ = await archiver.CaptureAsync(_client, Target("cisco_ios"), cancellationToken: Ct);

		// Assert
		ConfigRetrievalOptions read = Assert.Single(_client.ReadOptions);
		Assert.True(read.KeyedHash);
		Assert.Equal(_hashKey, read.HashKey.ToArray());
		ConfigArchiveEntry entry = Assert.Single(_store.Added);
		Assert.True(entry.IsKeyedHash);
		Assert.Equal(ConfigHash.ComputeKeyedNormalized(CONFIGURATION, _hashKey, "cisco_ios", new ConfigNormalizer()), entry.Sha256);
		Assert.DoesNotContain(_logger.Messages, static message => message.Level >= LogLevel.Warning);
	}

	[Fact]
	public async Task CaptureAsync_WithoutAHashKey_WarnsOnceAndShowsNoConfiguration()
	{
		// Arrange
		ConfigArchiver archiver = NewArchiver();

		// Act
		_ = await archiver.CaptureAsync(_client, Target("cisco_ios"), cancellationToken: Ct);
		_ = await archiver.CaptureAsync(_client, Target("cisco_ios"), cancellationToken: Ct);

		// Assert
		(LogLevel _, string message) = Assert.Single(_logger.Messages, static message => message.Level == LogLevel.Warning);
		Assert.DoesNotContain("edge-1", message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task CaptureAsync_OfAnUnredactedSnapshot_StoresNothing()
	{
		// Arrange
		_client.Redact = false;
		ConfigArchiver archiver = NewArchiver();

		// Act
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => archiver.CaptureAsync(_client, Target("cisco_ios"), cancellationToken: Ct));

		// Assert
		Assert.DoesNotContain(SECRET, exception.ToString(), StringComparison.Ordinal);
		Assert.Empty(_store.Added);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   \r\n\r\n")]
	public async Task CaptureAsync_OfAnEmptyConfiguration_StoresNothing(string configuration)
	{
		// Arrange
		_client.Configuration = configuration;
		ConfigArchiver archiver = NewArchiver();

		// Act
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => archiver.CaptureAsync(_client, Target("cisco_ios"), cancellationToken: Ct));

		// Assert
		Assert.Empty(_store.Added);
	}

	[Theory]
	[InlineData("chosen", "cmdb-100", "edge-1", "chosen")]
	[InlineData(null, "cmdb-100", "edge-1", "cmdb-100")]
	[InlineData(null, null, "edge-1", "edge-1")]
	public async Task CaptureAsync_ByArchiveKey_PrefersTheArgumentThenTheDeviceKeyThenTheName(string? archiveKey, string? deviceKey, string? name, string expected)
	{
		// Arrange
		DeviceTarget target = new("192.0.2.1", DeviceType: "cisco_ios", Name: name, DeviceKey: deviceKey);
		ConfigArchiver archiver = NewArchiver();

		// Act
		_ = await archiver.CaptureAsync(_client, target, archiveKey: archiveKey, cancellationToken: Ct);

		// Assert
		Assert.Equal(expected, Assert.Single(_store.Added).DeviceKey);
	}

	// The device types that the built-in redaction rules cover, each with a line of that platform that holds a secret.
	[Theory]
	[InlineData("cisco_ios", "snmp-server community Branch-Read-7 RO")]
	[InlineData("cisco_xe", "username ops secret 0 Branch-Read-7")]
	[InlineData("cisco_xr", "tacacs-server key 7 Branch-Read-7")]
	[InlineData("cisco_nxos", "snmp-server user ops network-operator auth sha Branch-Read-7 priv aes-128 Branch-Read-7")]
	[InlineData("cisco_asa", "failover key Branch-Read-7")]
	[InlineData("arista_eos", "username ops secret 0 Branch-Read-7")]
	[InlineData("juniper_junos", "set system radius-server 192.0.2.5 secret \"$9$Branch-Read-7\"")]
	[InlineData("juniper", "set system radius-server 192.0.2.5 secret \"$9$Branch-Read-7\"")]
	[InlineData("paloalto_panos", "set mgt-config users ops phash Branch-Read-7")]
	[InlineData("fortinet", "    set passwd ENC Branch-Read-7")]
	[InlineData("huawei", " local-user ops password irreversible-cipher Branch-Read-7")]
	[InlineData("huawei_vrp", " local-user ops password irreversible-cipher Branch-Read-7")]
	[InlineData("huawei_vrpv8", " local-user ops password irreversible-cipher Branch-Read-7")]
	[InlineData("vyos", "set service https api keys id ops key 'Branch-Read-7'")]
	public async Task CaptureAsync_OfACoveredDeviceType_StoresAVersionWithoutItsSecret(string deviceType, string secretLine)
	{
		// Arrange
		_client.Configuration = "hostname edge-1\r\n" + secretLine + "\r\n";
		ConfigArchiver archiver = NewArchiver();

		// Act
		_ = await archiver.CaptureAsync(_client, Target(deviceType), cancellationToken: Ct);

		// Assert
		ConfigArchiveEntry entry = Assert.Single(_store.Added);
		Assert.Equal(deviceType, entry.DeviceType);
		Assert.DoesNotContain(SECRET, entry.Text, StringComparison.Ordinal);
		Assert.Contains(ConfigRedactor.MASK, entry.Text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("mikrotik_routeros")]
	[InlineData("linux")]
	[InlineData("cisco_ftd")]
	[InlineData("cisco_ios_lab")]
	[InlineData("cisco_ioswlc")]
	[InlineData("vyatta_vyos")]
	[InlineData(null)]
	public async Task CaptureAsync_OfAnUncoveredDeviceType_StoresNothing(string? deviceType)
	{
		// Arrange
		_client.Configuration = UNCOVERED_CONFIGURATION;
		ConfigArchiver archiver = NewArchiver();

		// Act
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => archiver.CaptureAsync(_client, Target(deviceType), cancellationToken: Ct));

		// Assert
		Assert.DoesNotContain(UNCOVERED_SECRET, exception.ToString(), StringComparison.Ordinal);
		Assert.Empty(_store.Added);
	}

	[Fact]
	public async Task CaptureAsync_OfAnUncoveredDeviceTypeNamedWithoutAPattern_StoresNothing()
	{
		// Arrange
		_client.Configuration = UNCOVERED_CONFIGURATION;
		_options.UncoveredPlatforms.Add("mikrotik_routeros", []);

		// Act and assert: the options may be refused when the archiver is made or when it captures.
		_ = await Assert.ThrowsAsync<InvalidOperationException>(
			() => NewArchiver().CaptureAsync(_client, Target("mikrotik_routeros"), cancellationToken: Ct));
		Assert.Empty(_store.Added);
	}

	[Fact]
	public async Task CaptureAsync_OfAnUncoveredDeviceTypeNamedWithAPattern_MasksItBeforeStoring()
	{
		// Arrange
		Assert.Contains(UNCOVERED_SECRET, ConfigRedactor.Redact(UNCOVERED_CONFIGURATION), StringComparison.Ordinal);
		_client.Configuration = UNCOVERED_CONFIGURATION;
		_options.UncoveredPlatforms.Add("MikroTik_RouterOS", [@"shared-code=(?<secret>\S+)"]);
		ConfigArchiver archiver = NewArchiver();

		// Act
		_ = await archiver.CaptureAsync(_client, Target("mikrotik_routeros"), cancellationToken: Ct);

		// Assert
		ConfigArchiveEntry entry = Assert.Single(_store.Added);
		Assert.DoesNotContain(UNCOVERED_SECRET, entry.Text, StringComparison.Ordinal);
		Assert.Contains("shared-code=" + ConfigRedactor.MASK, entry.Text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, null)]
	[InlineData("", " ")]
	public async Task CaptureAsync_WithoutAnyArchiveKey_IsRefusedBeforeTheDeviceIsRead(string? deviceKey, string? name)
	{
		// Arrange: the host is never used as the key, because an address can move to another device.
		DeviceTarget target = new("192.0.2.1", DeviceType: "cisco_ios", Name: name, DeviceKey: deviceKey);
		ConfigArchiver archiver = NewArchiver();

		// Act
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => archiver.CaptureAsync(_client, target, cancellationToken: Ct));

		// Assert
		Assert.Empty(_client.Calls);
		Assert.Empty(_store.Added);
	}

	[Fact]
	public async Task CaptureAsync_OfATextLongerThanTheCap_StoresNothing()
	{
		// Arrange: the text is over the cap as it was read and under it once normalized, so only a check before normalizing refuses it.
		string redacted = ConfigRedactor.Redact(CONFIGURATION);
		_options.MaxTextChars = redacted.Length - 1;
		Assert.True(_normalizer.Normalize(redacted, "cisco_ios").Length <= _options.MaxTextChars);
		ConfigArchiver archiver = NewArchiver();

		// Act
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => archiver.CaptureAsync(_client, Target("cisco_ios"), cancellationToken: Ct));

		// Assert
		Assert.DoesNotContain("edge-1", exception.Message, StringComparison.Ordinal);
		Assert.Empty(_store.Added);
	}

	[Fact]
	public async Task CaptureAsync_OfATextExactlyAtTheCap_StoresAVersion()
	{
		// Arrange
		_options.MaxTextChars = ConfigRedactor.Redact(CONFIGURATION).Length;
		ConfigArchiver archiver = NewArchiver();

		// Act
		_ = await archiver.CaptureAsync(_client, Target("cisco_ios"), cancellationToken: Ct);

		// Assert
		_ = Assert.Single(_store.Added);
	}

	[Fact]
	public async Task CaptureAsync_OfATextThatNormalizesToNothing_StoresNothing()
	{
		// Arrange: the only line is one that the normalizer removes.
		_client.Configuration = "ntp clock-period 17179860\r\n";
		ConfigArchiver archiver = NewArchiver();

		// Act
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => archiver.CaptureAsync(_client, Target("cisco_ios"), cancellationToken: Ct));

		// Assert
		Assert.Empty(_store.Added);
	}

	[Fact]
	public async Task CaptureAsync_WithoutAHashKey_WarnsWithAnIdOfTheLogBlockOfThePackage()
	{
		// Arrange
		ConfigArchiver archiver = NewArchiver();

		// Act
		IReadOnlyList<string> violations = LogEventBlocks.Check(ArchiveLogBlock.OWNER, ArchiveLogBlock.Block);
		_ = await archiver.CaptureAsync(_client, Target("cisco_ios"), cancellationToken: Ct);

		// Assert
		Assert.Empty(violations);
		Assert.Equal((13000, 13099), (ArchiveLogBlock.Block.First, ArchiveLogBlock.Block.Last));
		int id = Assert.Single(_logger.EventIds);
		Assert.InRange(id, ArchiveLogBlock.Block.First, ArchiveLogBlock.Block.Last);
		Assert.Equal("ArchiveHashKeyMissing", Assert.Single(_logger.EventNames));
	}

	// The redaction rules read a line up to its line feed, and normalizing also breaks a line at a carriage return on its own. What follows the carriage return
	// becomes a line of the stored text, so the rules have to see it as one.
	[Fact]
	public async Task CaptureAsync_OfASecretAfterACarriageReturnOnItsOwn_StoresItMasked()
	{
		// Arrange: the text before the return is longer than the rest, so a terminal would show the two mixed.
		_client.Configuration = "hostname edge-1 with a description that is longer than what follows\r key Branch-Read-7\r\n";
		ConfigArchiver archiver = NewArchiver();

		// Act
		_ = await archiver.CaptureAsync(_client, Target("cisco_ios"), cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain(SECRET, Assert.Single(_store.Added).Text, StringComparison.Ordinal);
	}

	private static ConfigNormalizerOptions NormalizerOptions()
	{
		ConfigNormalizerOptions options = new();
		options.AdditionalPatterns.Add("^ntp clock-period ");
		return options;
	}

	private static DeviceTarget Target(string? deviceType) =>
		new("192.0.2.1", DeviceType: deviceType, Name: "edge-1", DeviceKey: "cmdb-100") { Actor = new OperationActor("netops") };

	private ConfigArchiver NewArchiver() => new(_store, _normalizer, _options, _time, _logger);

	private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}
}
