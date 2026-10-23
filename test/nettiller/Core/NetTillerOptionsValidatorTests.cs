// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="NetTillerOptionsValidator"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerOptionsValidatorTests
{
	private static readonly NetTillerOptionsValidator _validator = new();

	private static ValidateOptionsResult Validate(Action<NetTillerOptions>? configure = null, string? name = null)
	{
		// The baseline is valid without addressing any device.
		NetTillerOptions options = new();
		configure?.Invoke(options);
		return _validator.Validate(name, options);
	}

	private static string[] FailuresOf(ValidateOptionsResult result) => [.. result.Failures ?? []];

	#region Valid baselines

	/// <summary>
	/// Verifies that the default options are valid: credentials and host are supplied at run time, so they are not required here.
	/// </summary>
	[Fact]
	public void Validate_WithDefaultOptions_Succeeds()
	{
		// Act
		ValidateOptionsResult result = Validate();

		// Assert
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies that fully specified valid options pass.
	/// </summary>
	[Fact]
	public void Validate_WithFullValidOptions_Succeeds()
	{
		// Act
		ValidateOptionsResult result = Validate(o =>
		{
			o.Host = "sw01.example.com";
			o.Port = 2222;
			o.DeviceType = "cisco_ios";
			o.Username = "netops";
			o.Password = "pw";
			o.PrivateKeyPath = "/keys/id";
			o.PrivateKeyPassphrase = "phrase";
			o.SecretLinePatterns.Add(@"^\s*snmp-server community \S+");
			o.FileTransferRoot = Path.GetTempPath();
			o.SessionLogDirectory = Path.Combine(Path.GetTempPath(), "logs");
		});

		// Assert
		Assert.True(result.Succeeded, string.Join("; ", FailuresOf(result)));
	}

	#endregion

	#region Ranges

	/// <summary>
	/// Verifies that the port range is enforced.
	/// </summary>
	/// <param name="port">The invalid port.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-5)]
	[InlineData(65536)]
	public void Validate_WithPortOutOfRange_Fails(int port)
	{
		// Act
		ValidateOptionsResult result = Validate(o => o.Port = port);

		// Assert
		Assert.Contains("Port", Assert.Single(FailuresOf(result)), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the three timeouts must be positive.
	/// </summary>
	/// <param name="property">The property under test.</param>
	[Theory]
	[InlineData("ConnectionTimeout")]
	[InlineData("ReadTimeout")]
	[InlineData("ConfigReadTimeout")]
	public void Validate_WithNonPositiveTimeout_Fails(string property)
	{
		// Act
		ValidateOptionsResult result = Validate(o =>
		{
			switch (property)
			{
				case "ConnectionTimeout":
					o.ConnectionTimeout = TimeSpan.Zero;
					break;
				case "ReadTimeout":
					o.ReadTimeout = TimeSpan.FromSeconds(-1);
					break;
				default:
					o.ConfigReadTimeout = TimeSpan.Zero;
					break;
			}
		});

		// Assert
		Assert.Contains(property, Assert.Single(FailuresOf(result)), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the file transfer timeout defaults to 30 minutes and that positive values up to int.MaxValue milliseconds are accepted.
	/// </summary>
	[Fact]
	public void Validate_WithFileTransferTimeouts_AcceptsThePositiveRange()
	{
		// Act & Assert
		Assert.Equal(TimeSpan.FromMinutes(30), new NetTillerOptions().FileTransferTimeout);
		Assert.True(Validate().Succeeded);
		Assert.True(Validate(o => o.FileTransferTimeout = TimeSpan.FromSeconds(1)).Succeeded);
		Assert.True(Validate(o => o.FileTransferTimeout = TimeSpan.FromHours(6)).Succeeded);
		Assert.True(Validate(o => o.FileTransferTimeout = TimeSpan.FromMilliseconds(int.MaxValue)).Succeeded);
	}

	/// <summary>
	/// Verifies that a zero, negative, infinite, or oversized file transfer timeout is rejected and named in the failure, prefixed with a keyed domain.
	/// </summary>
	/// <param name="milliseconds">The invalid timeout in milliseconds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(-5000)]
	[InlineData((long)int.MaxValue + 1)]
	public void Validate_WithInvalidFileTransferTimeout_Fails(long milliseconds)
	{
		// Act
		ValidateOptionsResult unkeyed = Validate(o => o.FileTransferTimeout = TimeSpan.FromMilliseconds(milliseconds));
		ValidateOptionsResult keyed = Validate(o => o.FileTransferTimeout = TimeSpan.FromMilliseconds(milliseconds), "lab");

		// Assert
		string failure = Assert.Single(FailuresOf(unkeyed));
		Assert.StartsWith("FileTransferTimeout must be positive", failure, StringComparison.Ordinal);
		Assert.StartsWith("[lab] FileTransferTimeout", Assert.Single(FailuresOf(keyed)), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the session close timeout defaults to 10 seconds and that positive values up to int.MaxValue milliseconds are accepted.
	/// </summary>
	[Fact]
	public void Validate_WithSessionCloseTimeouts_AcceptsThePositiveRange()
	{
		// Act & Assert
		Assert.Equal(TimeSpan.FromSeconds(10), new NetTillerOptions().SessionCloseTimeout);
		Assert.True(Validate().Succeeded);
		Assert.True(Validate(o => o.SessionCloseTimeout = TimeSpan.FromMilliseconds(1)).Succeeded);
		Assert.True(Validate(o => o.SessionCloseTimeout = TimeSpan.FromMinutes(2)).Succeeded);
		Assert.True(Validate(o => o.SessionCloseTimeout = TimeSpan.FromMilliseconds(int.MaxValue)).Succeeded);
	}

	/// <summary>
	/// Verifies that a zero, negative, infinite, or oversized session close timeout is rejected and named in the failure, prefixed with a keyed domain: a close must always be bounded.
	/// </summary>
	/// <param name="milliseconds">The invalid timeout in milliseconds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(-5000)]
	[InlineData((long)int.MaxValue + 1)]
	public void Validate_WithInvalidSessionCloseTimeout_Fails(long milliseconds)
	{
		// Act
		ValidateOptionsResult unkeyed = Validate(o => o.SessionCloseTimeout = TimeSpan.FromMilliseconds(milliseconds));
		ValidateOptionsResult keyed = Validate(o => o.SessionCloseTimeout = TimeSpan.FromMilliseconds(milliseconds), "lab");

		// Assert
		string failure = Assert.Single(FailuresOf(unkeyed));
		Assert.StartsWith("SessionCloseTimeout must be positive", failure, StringComparison.Ordinal);
		Assert.StartsWith("[lab] SessionCloseTimeout", Assert.Single(FailuresOf(keyed)), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the acquire timeout accepts zero, positive, and infinite values but not other negatives.
	/// </summary>
	[Fact]
	public void Validate_WithSessionAcquireTimeouts_AcceptsZeroPositiveAndInfiniteOnly()
	{
		// Act & Assert
		Assert.True(Validate(o => o.SessionAcquireTimeout = TimeSpan.Zero).Succeeded);
		Assert.True(Validate(o => o.SessionAcquireTimeout = TimeSpan.FromMinutes(2)).Succeeded);
		Assert.True(Validate(o => o.SessionAcquireTimeout = Timeout.InfiniteTimeSpan).Succeeded);
		Assert.False(Validate(o => o.SessionAcquireTimeout = TimeSpan.FromSeconds(-2)).Succeeded);
	}

	/// <summary>
	/// Verifies that negative read timeouts fail (a negative timeout never times a pattern read out).
	/// </summary>
	[Fact]
	public void Validate_WithNegativeReadTimeouts_FailsForBoth()
	{
		// Act
		string[] failures = FailuresOf(Validate(o =>
		{
			o.ReadTimeout = TimeSpan.FromMilliseconds(-1);
			o.ConfigReadTimeout = Timeout.InfiniteTimeSpan;
		}));

		// Assert
		Assert.Equal(2, failures.Length);
		Assert.Contains(failures, failure => failure.Contains("ReadTimeout must be positive", StringComparison.Ordinal) && !failure.Contains("ConfigReadTimeout", StringComparison.Ordinal));
		Assert.Contains(failures, failure => failure.Contains("ConfigReadTimeout must be positive", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the buffered-output limit must be at least one character and that its default is valid.
	/// </summary>
	/// <param name="limit">The limit under test.</param>
	/// <param name="valid">Whether it is accepted.</param>
	[Theory]
	[InlineData(0, false)]
	[InlineData(-1, false)]
	[InlineData(1, true)]
	[InlineData(16 * 1024 * 1024, true)]
	[InlineData(int.MaxValue, true)]
	public void Validate_WithBufferedOutputLimit_AcceptsPositiveValuesOnly(int limit, bool valid)
	{
		// Act
		ValidateOptionsResult result = Validate(o => o.MaxBufferedOutputLength = limit);

		// Assert
		Assert.Equal(valid, result.Succeeded);
		if (!valid)
		{
			Assert.Contains("MaxBufferedOutputLength", Assert.Single(FailuresOf(result)), StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that at least one session per device must be allowed.
	/// </summary>
	[Fact]
	public void Validate_WithNoSessionsAllowed_Fails()
	{
		// Act
		ValidateOptionsResult result = Validate(o => o.MaxConcurrentSessionsPerDevice = 0);

		// Assert
		Assert.Contains("MaxConcurrentSessionsPerDevice", Assert.Single(FailuresOf(result)), StringComparison.Ordinal);
	}

	#endregion

	#region Blank values

	/// <summary>
	/// Verifies that blank host, device type, key, key path, and directories are rejected while null (unset) is fine.
	/// </summary>
	[Fact]
	public void Validate_WithBlankOptionalValues_Fails()
	{
		// Act
		ValidateOptionsResult result = Validate(o =>
		{
			o.Host = " ";
			o.DeviceType = "";
			o.PrivateKey = " ";
			o.PrivateKeyPath = "";
			o.SessionLogDirectory = " ";
		});

		// Assert
		string[] failures = FailuresOf(result);
		Assert.Equal(5, failures.Length);
		Assert.Contains(failures, static f => f.StartsWith("Host", StringComparison.Ordinal));
		Assert.Contains(failures, static f => f.StartsWith("DeviceType", StringComparison.Ordinal));
		Assert.Contains(failures, static f => f.StartsWith("PrivateKey must", StringComparison.Ordinal));
		Assert.Contains(failures, static f => f.StartsWith("PrivateKeyPath", StringComparison.Ordinal));
		Assert.Contains(failures, static f => f.StartsWith("SessionLogDirectory", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the file transfer root must be an absolute path.
	/// </summary>
	[Fact]
	public void Validate_WithRelativeFileTransferRoot_Fails()
	{
		// Act
		ValidateOptionsResult result = Validate(o => o.FileTransferRoot = "relative/dir");

		// Assert
		Assert.Contains("FileTransferRoot", Assert.Single(FailuresOf(result)), StringComparison.Ordinal);
	}

	#endregion

	#region Key material

	/// <summary>
	/// Verifies that a passphrase without a key is inconsistent.
	/// </summary>
	[Fact]
	public void Validate_WithPassphraseButNoKey_Fails()
	{
		// Act
		ValidateOptionsResult result = Validate(o => o.PrivateKeyPassphrase = "phrase");

		// Assert
		Assert.Contains("PrivateKeyPassphrase", Assert.Single(FailuresOf(result)), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a passphrase is fine with either a key text or a key path.
	/// </summary>
	[Fact]
	public void Validate_WithPassphraseAndEitherKeyForm_Succeeds()
	{
		// Act & Assert
		Assert.True(Validate(o =>
		{
			o.PrivateKey = "-----BEGIN-----";
			o.PrivateKeyPassphrase = "phrase";
		}).Succeeded);
		Assert.True(Validate(o =>
		{
			o.PrivateKeyPath = "/keys/id";
			o.PrivateKeyPassphrase = "phrase";
		}).Succeeded);
	}

	#endregion

	#region Patterns and reporting

	/// <summary>
	/// Verifies that an invalid secret-line regular expression is reported with its index.
	/// </summary>
	[Fact]
	public void Validate_WithInvalidSecretLinePattern_Fails()
	{
		// Act
		ValidateOptionsResult result = Validate(o =>
		{
			o.SecretLinePatterns.Add("valid.*");
			o.SecretLinePatterns.Add("(unclosed");
			o.SecretLinePatterns.Add(" ");
		});

		// Assert
		string[] failures = FailuresOf(result);
		Assert.Equal(2, failures.Length);
		Assert.Contains("SecretLinePatterns[1]", failures[0], StringComparison.Ordinal);
		Assert.Contains("SecretLinePatterns[2]", failures[1], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that every problem is reported together, prefixed with the credential domain of a keyed registration.
	/// </summary>
	[Fact]
	public void Validate_WithSeveralProblemsInAKeyedDomain_ReportsAllPrefixedWithTheKey()
	{
		// Act
		ValidateOptionsResult result = Validate(
			o =>
			{
				o.Port = 0;
				o.MaxConcurrentSessionsPerDevice = 0;
			},
			name: "lab");

		// Assert
		string[] failures = FailuresOf(result);
		Assert.Equal(2, failures.Length);
		Assert.All(failures, static f => Assert.StartsWith("[lab] ", f, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the default options name adds no prefix.
	/// </summary>
	[Fact]
	public void Validate_WithTheDefaultName_AddsNoPrefix()
	{
		// Act
		ValidateOptionsResult result = Validate(o => o.Port = 0, name: Options.DefaultName);

		// Assert
		Assert.StartsWith("Port", Assert.Single(FailuresOf(result)), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure message never contains a configured secret.
	/// </summary>
	[Fact]
	public void Validate_FailureMessages_NeverContainSecrets()
	{
		// Act
		ValidateOptionsResult result = Validate(o =>
		{
			o.Port = 0;
			o.Password = "pa55word-value";
			o.PrivilegedModeSecret = "enable-secret-value";
			o.PrivateKey = "key-text-value";
			o.PrivateKeyPassphrase = "phrase-value";
		});

		// Assert
		string text = string.Join("\n", FailuresOf(result));
		Assert.DoesNotContain("pa55word-value", text, StringComparison.Ordinal);
		Assert.DoesNotContain("enable-secret-value", text, StringComparison.Ordinal);
		Assert.DoesNotContain("key-text-value", text, StringComparison.Ordinal);
		Assert.DoesNotContain("phrase-value", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a null options instance fails instead of throwing.
	/// </summary>
	[Fact]
	public void Validate_WithNullOptions_Fails()
	{
		// Act
		ValidateOptionsResult result = _validator.Validate(null, null!);

		// Assert
		Assert.True(result.Failed);
	}

	#endregion
}
