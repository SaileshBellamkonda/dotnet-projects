// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Tests of <see cref="ConfigDriftAnalyzer"/> over a store in memory. The expectations are the drift rules of the package: the latest version is compared with the one before it
/// or with an intended text; a different hash with equal redacted text is a change of a secret only; hashes of different kinds are not compared; the hunks are capped; and the
/// intended text is masked and normalized like a capture before it is compared.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigDriftAnalyzerTests
{
	private const string KEY = "cmdb-100";

	private const string BASE_TEXT = "hostname edge-1\ninterface Gi0/1\n description uplink\nntp server 192.0.2.1";

	private const string CHANGED_TEXT = "hostname edge-1\ninterface Gi0/1\n description downlink\nntp server 192.0.2.1";

	private readonly InMemoryConfigArchiveStore _store = new(4 * 1024 * 1024);

	private readonly ConfigNormalizer _normalizer = new();

	private readonly ConfigArchiveOptions _options = new();

	private readonly NetTillerOptions _clientOptions = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	#region Against the previous version

	[Fact]
	public async Task AgainstPreviousAsync_WithoutAVersion_HasNoBaseline()
	{
		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstPreviousAsync(KEY, cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigDriftStatus.NoBaseline, drift.Status);
		Assert.Equal(KEY, drift.DeviceKey);
		Assert.Equal(ConfigSource.Running, drift.Source);
		Assert.Null(drift.CurrentVersionId);
		Assert.Null(drift.BaselineVersionId);
	}

	[Fact]
	public async Task AgainstPreviousAsync_WithOneVersion_HasNoBaseline()
	{
		// Arrange
		string id = await AddAsync(BASE_TEXT, "aa");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstPreviousAsync(KEY, cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigDriftStatus.NoBaseline, drift.Status);
		Assert.Equal(id, drift.CurrentVersionId);
		Assert.Equal("edge-1", drift.Name);
		Assert.Equal("cisco_ios", drift.DeviceType);
		Assert.Empty(drift.Hunks);
	}

	[Fact]
	public async Task AgainstPreviousAsync_WithAChangedLine_ShowsTheHunkFromTheOldVersionToTheNew()
	{
		// Arrange: a version of the other source must take no part.
		string previous = await AddAsync(BASE_TEXT, "aa");
		_ = await AddAsync("hostname other", "cc", source: ConfigSource.Startup);
		string latest = await AddAsync(CHANGED_TEXT, "bb");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstPreviousAsync(KEY, cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigDriftStatus.Changed, drift.Status);
		Assert.Equal(latest, drift.CurrentVersionId);
		Assert.Equal(previous, drift.BaselineVersionId);
		Assert.Equal(1, drift.AddedCount);
		Assert.Equal(1, drift.RemovedCount);
		ConfigDiffHunk hunk = Assert.Single(drift.Hunks);
		Assert.Contains(hunk.Lines, static line => line.Kind == ConfigDiffLineKind.Removed && line.Text == " description uplink");
		Assert.Contains(hunk.Lines, static line => line.Kind == ConfigDiffLineKind.Added && line.Text == " description downlink");
		Assert.False(drift.IsTruncated);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AgainstPreviousAsync_WithEqualTextAndAnotherHashOfTheSameKind_IsASecretOnlyChange(bool keyed)
	{
		// Arrange
		_ = await AddAsync(BASE_TEXT, "aa", keyed);
		_ = await AddAsync(BASE_TEXT, "bb", keyed);

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstPreviousAsync(KEY, cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigDriftStatus.SecretOnlyChange, drift.Status);
		Assert.Empty(drift.Hunks);
		Assert.NotNull(drift.BaselineVersionId);
	}

	[Theory]
	[InlineData(false, BASE_TEXT, ConfigDriftStatus.NoChange)]
	[InlineData(true, BASE_TEXT, ConfigDriftStatus.NoChange)]
	[InlineData(false, CHANGED_TEXT, ConfigDriftStatus.Changed)]
	public async Task AgainstPreviousAsync_WithHashesOfDifferentKinds_ComparesTheTextOnly(bool previousKeyed, string latestText, ConfigDriftStatus expected)
	{
		// Arrange: a key was set, or removed, between the two captures, so the hashes differ whatever the device did.
		_ = await AddAsync(BASE_TEXT, "aa", previousKeyed);
		_ = await AddAsync(latestText, "bb", !previousKeyed);

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstPreviousAsync(KEY, cancellationToken: Ct);

		// Assert
		Assert.Equal(expected, drift.Status);
	}

	[Fact]
	public async Task AgainstPreviousAsync_WithTextsThatDifferTooMuch_GivesCountsAndNoHunks()
	{
		// Arrange: every line differs, which is more edits than the line diff takes on.
		_ = await AddAsync(Lines("old", 1500), "aa");
		_ = await AddAsync(Lines("new", 1500), "bb");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstPreviousAsync(KEY, cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigDriftStatus.TooLarge, drift.Status);
		Assert.Equal(1500, drift.AddedCount);
		Assert.Equal(1500, drift.RemovedCount);
		Assert.Empty(drift.Hunks);
	}

	#endregion

	#region Caps

	[Fact]
	public async Task AgainstPreviousAsync_WithMoreHunksThanTheCap_KeepsTheFirstOnes()
	{
		// Arrange: ten changes, far enough apart to be ten hunks.
		_options.MaxDriftHunks = 2;
		_ = await AddAsync(Lines("line", 200), "aa");
		_ = await AddAsync(ChangeEveryTwentieth(Lines("line", 200)), "bb");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstPreviousAsync(KEY, cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigDriftStatus.Changed, drift.Status);
		Assert.Equal(2, drift.Hunks.Count);
		Assert.Equal(1, drift.Hunks[0].OldStart);
		Assert.True(drift.IsTruncated);
		Assert.Equal(10, drift.AddedCount);
		Assert.Equal(10, drift.RemovedCount);
	}

	[Theory]
	[InlineData(5)]
	[InlineData(12)]
	public async Task AgainstPreviousAsync_WithMoreLinesThanTheCap_CutsTheHunksAndKeepsTheirCountsTrue(int cap)
	{
		// Arrange
		_options.MaxDriftLines = cap;
		_ = await AddAsync(Lines("line", 200), "aa");
		_ = await AddAsync(ChangeEveryTwentieth(Lines("line", 200)), "bb");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstPreviousAsync(KEY, cancellationToken: Ct);

		// Assert
		Assert.Equal(cap, drift.Hunks.Sum(static hunk => hunk.Lines.Count));
		Assert.True(drift.IsTruncated);
		Assert.All(drift.Hunks, static hunk =>
		{
			Assert.Equal(hunk.Lines.Count(static line => line.OldLineNumber is not null), hunk.OldCount);
			Assert.Equal(hunk.Lines.Count(static line => line.NewLineNumber is not null), hunk.NewCount);
		});
	}

	[Fact]
	public async Task AgainstPreviousAsync_WithACutHunkThatKeepsNoLineOfOneSide_StartsThatSideBeforeTheHunk()
	{
		// Arrange: one line replaces another at the top, and the cap keeps only the removed one. A side without lines starts at the line before, as in a unified diff.
		_options.MaxDriftLines = 1;
		_ = await AddAsync("hostname old\nend", "aa");
		_ = await AddAsync("hostname new\nend", "bb");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstPreviousAsync(KEY, cancellationToken: Ct);

		// Assert
		ConfigDiffHunk hunk = Assert.Single(drift.Hunks);
		Assert.Equal((1, 1, 0, 0), (hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount));
	}

	[Theory]
	[InlineData(0, 500)]
	[InlineData(50, 0)]
	public async Task AgainstPreviousAsync_WithACapOfZero_GivesCountsAndNoHunks(int hunks, int lines)
	{
		// Arrange
		_options.MaxDriftHunks = hunks;
		_options.MaxDriftLines = lines;
		_ = await AddAsync(BASE_TEXT, "aa");
		_ = await AddAsync(CHANGED_TEXT, "bb");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstPreviousAsync(KEY, cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigDriftStatus.Changed, drift.Status);
		Assert.Empty(drift.Hunks);
		Assert.True(drift.IsTruncated);
		Assert.Equal(1, drift.AddedCount);
	}

	[Theory]
	[InlineData(-1, 500)]
	[InlineData(50, -1)]
	public void Constructor_WithANegativeCap_IsRefused(int hunks, int lines)
	{
		// Arrange
		_options.MaxDriftHunks = hunks;
		_options.MaxDriftLines = lines;

		// Act and assert
		_ = Assert.Throws<ArgumentOutOfRangeException>(NewAnalyzer);
	}

	#endregion

	#region Against an intended configuration

	[Fact]
	public async Task AgainstIntendedAsync_WithTheIntendedTextOfACapture_IsNoChange()
	{
		// Arrange: a capture of a device with secrets, and an intended text that is what the device prints, with its secrets and other spacing.
		const string printed = "hostname edge-1\r\nsnmp-server community Branch-Read-7 RO\r\ninterface Gi0/1\r\n";
		ScriptedNetTillerClient client = new() { Configuration = printed };
		ConfigArchiver archiver = new(_store, _normalizer, _options, TimeProvider.System, new RecordingLogger<ConfigArchiver>());
		_ = await archiver.CaptureAsync(client, new DeviceTarget("192.0.2.1", DeviceType: "cisco_ios", DeviceKey: KEY), cancellationToken: Ct);
		FixedIntended intended = new("\r\nhostname edge-1   \r\nsnmp-server community Other-Value-2 RO\r\ninterface Gi0/1\r\n\r\n");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstIntendedAsync(KEY, intended, cancellationToken: Ct);

		// Assert: a masked value equals a masked value, so an intended secret is not compared.
		Assert.Equal(ConfigDriftStatus.NoChange, drift.Status);
		Assert.Null(drift.BaselineVersionId);
		Assert.NotNull(drift.CurrentVersionId);
		Assert.Equal(KEY, intended.Asked!.DeviceKey);
	}

	[Fact]
	public async Task AgainstIntendedAsync_WithADifference_ShowsItWithoutAnIntendedSecret()
	{
		// Arrange
		_ = await AddAsync(CHANGED_TEXT, "aa");
		FixedIntended intended = new(BASE_TEXT + "\nsnmp-server community Intended-Secret-3 RO");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstIntendedAsync(KEY, intended, cancellationToken: Ct);

		// Assert: the intended text is the old side, so what the device lacks is removed and what it has in addition is added.
		Assert.Equal(ConfigDriftStatus.Changed, drift.Status);
		List<ConfigDiffLine> lines = [.. drift.Hunks.SelectMany(static hunk => hunk.Lines)];
		Assert.Contains(lines, static line => line.Kind == ConfigDiffLineKind.Removed && line.Text == " description uplink");
		Assert.Contains(lines, static line => line.Kind == ConfigDiffLineKind.Added && line.Text == " description downlink");
		Assert.Contains(lines, static line => line.Kind == ConfigDiffLineKind.Removed && line.Text.Contains(ConfigRedactor.MASK, StringComparison.Ordinal));
		Assert.DoesNotContain(lines, static line => line.Text.Contains("Intended-Secret-3", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AgainstIntendedAsync_WithAPatternOfTheHost_MasksTheIntendedTextWithIt(bool patternOfTheClient)
	{
		// Arrange: no built-in rule masks shared-code. The host names a pattern for the client, or for the device type in the archive.
		const string intendedLine = "radius shared-code=Branch-Code-1";
		Assert.Contains("Branch-Code-1", ConfigRedactor.Redact(intendedLine), StringComparison.Ordinal);
		if (patternOfTheClient)
		{
			_clientOptions.SecretLinePatterns.Add(@"shared-code=(?<secret>\S+)");
		}
		else
		{
			_options.UncoveredPlatforms.Add("CISCO_IOS", [@"shared-code=(?<secret>\S+)"]);
		}

		_ = await AddAsync("radius shared-code=" + ConfigRedactor.MASK, "aa");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstIntendedAsync(KEY, new FixedIntended(intendedLine), cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigDriftStatus.NoChange, drift.Status);
	}

	[Fact]
	public async Task AgainstIntendedAsync_WithoutAnIntendedText_HasNoBaseline()
	{
		// Arrange
		string id = await AddAsync(BASE_TEXT, "aa");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstIntendedAsync(KEY, new FixedIntended(null), cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigDriftStatus.NoBaseline, drift.Status);
		Assert.Equal(id, drift.CurrentVersionId);
	}

	[Fact]
	public async Task AgainstIntendedAsync_WithoutAVersion_HasNoBaselineAndAsksForNoIntendedText()
	{
		// Arrange
		FixedIntended intended = new(BASE_TEXT);

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstIntendedAsync(KEY, intended, ConfigSource.Startup, Ct);

		// Assert
		Assert.Equal(ConfigDriftStatus.NoBaseline, drift.Status);
		Assert.Equal(ConfigSource.Startup, drift.Source);
		Assert.Null(intended.Asked);
	}

	[Fact]
	public async Task AgainstIntendedAsync_ForADeviceTypeThatCannotBeMasked_IsNotComparableAndShowsNoLine()
	{
		// Arrange: the version was stored while the host named the platform; without the pattern the intended text cannot be masked.
		_ = await AddAsync("set name=edge-2", "aa", deviceType: "mikrotik_routeros");
		FixedIntended intended = new("add shared-code=Branch-Code-1");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstIntendedAsync(KEY, intended, cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigDriftStatus.NotComparable, drift.Status);
		Assert.Empty(drift.Hunks);
	}

	[Theory]
	[InlineData("")]
	[InlineData("  \r\n\r\n")]
	public async Task AgainstIntendedAsync_WithAnIntendedTextThatHoldsNothing_IsNotComparable(string text)
	{
		// Arrange
		_ = await AddAsync(BASE_TEXT, "aa");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstIntendedAsync(KEY, new FixedIntended(text), cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigDriftStatus.NotComparable, drift.Status);
		Assert.Empty(drift.Hunks);
	}

	[Fact]
	public async Task AgainstIntendedAsync_WithAnIntendedTextOverTheTextCap_IsTooLarge()
	{
		// Arrange
		_ = await AddAsync("hostname edge-1", "aa");
		_options.MaxTextChars = 20;

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstIntendedAsync(KEY, new FixedIntended(BASE_TEXT), cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigDriftStatus.TooLarge, drift.Status);
		Assert.Empty(drift.Hunks);
	}

	#endregion

	// An intended file with old line ends: normalizing makes a line of what follows a carriage return, so the rules have to see it as one.
	[Fact]
	public async Task AgainstIntendedAsync_WithASecretAfterACarriageReturnOnItsOwn_ShowsItMasked()
	{
		// Arrange
		_ = await AddAsync(BASE_TEXT, "aa");
		FixedIntended intended = new("hostname edge-1 with a description that is longer than what follows\r key Branch-Read-7");

		// Act
		ConfigDrift drift = await NewAnalyzer().AgainstIntendedAsync(KEY, intended, cancellationToken: Ct);

		// Assert
		Assert.NotEmpty(drift.Hunks);
		Assert.DoesNotContain(drift.Hunks.SelectMany(static hunk => hunk.Lines), static line => line.Text.Contains("Branch-Read-7", StringComparison.Ordinal));
	}

	private static string Lines(string word, int count) =>
		string.Join('\n', Enumerable.Range(1, count).Select(number => word + " " + number.ToString(CultureInfo.InvariantCulture)));

	private static string ChangeEveryTwentieth(string text) =>
		string.Join('\n', text.Split('\n').Select(static (line, index) => index % 20 == 0 ? line + " changed" : line));

	private ConfigDriftAnalyzer NewAnalyzer() => new(_store, _normalizer, _options, _clientOptions);

	private async Task<string> AddAsync(string text, string hash, bool keyed = false, string deviceType = "cisco_ios", ConfigSource source = ConfigSource.Running)
	{
		ConfigArchiveAddResult result = await _store.AddAsync(
			new ConfigArchiveEntry
			{
				DeviceKey = KEY,
				Name = "edge-1",
				Source = source,
				DeviceType = deviceType,
				Text = text,
				Sha256 = hash,
				IsKeyedHash = keyed,
				CapturedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
			},
			Ct);

		Assert.Equal(ConfigArchiveAddStatus.Added, result.Status);
		return result.VersionId;
	}

	// An intended source with one text, which keeps the version it was asked for.
	private sealed class FixedIntended(string? text) : IIntendedConfigSource
	{
		public ConfigArchiveEntry? Asked { get; private set; }

		public Task<string?> GetAsync(ConfigArchiveEntry current, CancellationToken cancellationToken = default)
		{
			Asked = current;
			return Task.FromResult(text);
		}
	}
}
