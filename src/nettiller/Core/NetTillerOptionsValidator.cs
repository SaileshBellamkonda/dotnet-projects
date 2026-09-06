// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Validates <see cref="NetTillerOptions"/> for every credential domain (the options name is the service key).
/// </summary>
/// <remarks>
/// <para>
/// Only what can be decided from the options alone is checked: port and timeout ranges, the concurrency and buffered-output limits, key material
/// consistency, and the regular expressions. Credentials are deliberately not required here: they may come from <see cref="DeviceTarget.Credentials"/>
/// or an <see cref="IDeviceCredentialProvider"/>, so their presence is checked when a connection is resolved. What belongs to a wire protocol (the host-key
/// pins and the jump host of SSH) is validated by the options of that protocol's package.
/// </para>
/// <para>
/// All failures are reported together, each prefixed with the credential domain when it is a keyed one. No message contains a
/// secret value.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<NetTillerOptions>, so it is not actually unused.")]
internal sealed class NetTillerOptionsValidator : IValidateOptions<NetTillerOptions>
{
	/// <summary>The fixed text of the refusal of a recording of the sessions together with redacted command output; nothing of a device is part of it.</summary>
	internal const string RECORDING_WITH_REDACTION_MESSAGE =
		"NetTillerOptions.RedactCommandOutput cannot be used together with a recording of the sessions (NetTillerOptions.SessionLogDirectory, a transcript sink, or DeviceConnectionOptions.TranscriptWriter or TranscriptSink): a recording receives the device text as the device printed it. Turn one of the two off.";

	private static readonly TimeSpan _patternTimeout = TimeSpan.FromSeconds(1);

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, NetTillerOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("NetTillerOptions instance is null.");
		}

		string prefix = string.IsNullOrEmpty(name) || string.Equals(name, Options.DefaultName, StringComparison.Ordinal)
			? string.Empty
			: $"[{name}] ";
		List<string> failures = [];
		void Fail(string message) => failures.Add(prefix + message);

		if (options.Host is not null && string.IsNullOrWhiteSpace(options.Host))
		{
			Fail("Host must not be blank; leave it unset to require a host per device.");
		}

		if (options.Port is < 1 or > 65535)
		{
			Fail($"Port {options.Port} is out of range (1-65535).");
		}

		if (options.DeviceType is not null && string.IsNullOrWhiteSpace(options.DeviceType))
		{
			Fail("DeviceType must not be blank; leave it unset to require a device type per device.");
		}

		if (options.EnterSequence is not null && !EnterSequenceText.TryParse(options.EnterSequence, out _, out string? enterProblem))
		{
			Fail($"EnterSequence is not valid: {enterProblem}");
		}

		foreach (KeyValuePair<string, string> entry in options.EnterSequences)
		{
			if (string.IsNullOrWhiteSpace(entry.Key))
			{
				Fail("EnterSequences must not hold a blank device type.");
			}
			else if (!EnterSequenceText.TryParse(entry.Value, out _, out string? entryProblem))
			{
				Fail($"EnterSequences['{entry.Key}'] is not valid: {entryProblem}");
			}
		}

		ValidatePositive(options.ConnectionTimeout, nameof(NetTillerOptions.ConnectionTimeout), Fail);
		ValidatePositive(options.ReadTimeout, nameof(NetTillerOptions.ReadTimeout), Fail);
		ValidatePositive(options.ConfigReadTimeout, nameof(NetTillerOptions.ConfigReadTimeout), Fail);
		ValidatePositive(options.FileTransferTimeout, nameof(NetTillerOptions.FileTransferTimeout), Fail);
		ValidatePositive(options.FileTransferStartTimeout, nameof(NetTillerOptions.FileTransferStartTimeout), Fail);
		ValidatePositive(options.SessionCloseTimeout, nameof(NetTillerOptions.SessionCloseTimeout), Fail);
		ValidatePositive(options.ApprovalTimeout, nameof(NetTillerOptions.ApprovalTimeout), Fail);

		// Not ValidatePositive: the timer of a bound counts whole milliseconds, so a bound under one millisecond would be none, and every call to a gate or a guard that answers asynchronously would expire at once.
		if (options.GovernanceCallTimeout is { } governanceCallTimeout
			&& (governanceCallTimeout < TimeSpan.FromMilliseconds(1) || governanceCallTimeout > TimeSpan.FromMilliseconds(int.MaxValue)))
		{
			Fail($"{nameof(NetTillerOptions.GovernanceCallTimeout)} must be at least one millisecond and at most int.MaxValue milliseconds.");
		}

		if (!Enum.IsDefined(options.AuditFailureMode))
		{
			Fail("AuditFailureMode must be FailOpen or FailClosed.");
		}

		// The gate makes a timeout source of it only when the slot is busy (a wait longer than uint.MaxValue - 1 ms throws ArgumentOutOfRangeException there, and only
		// under contention, so the failure would not show until the device is busy); int.MaxValue ms (about 24 days) is the bound of the sibling timeouts.
		if ((options.SessionAcquireTimeout < TimeSpan.Zero && options.SessionAcquireTimeout != Timeout.InfiniteTimeSpan)
			|| options.SessionAcquireTimeout > TimeSpan.FromMilliseconds(int.MaxValue))
		{
			Fail("SessionAcquireTimeout must be zero (do not wait), positive and at most int.MaxValue milliseconds, or Timeout.InfiniteTimeSpan.");
		}

		if (options.MaxConcurrentSessionsPerDevice < 1)
		{
			Fail("MaxConcurrentSessionsPerDevice must be at least 1.");
		}

		if (options.MaxBufferedOutputLength < 1)
		{
			Fail("MaxBufferedOutputLength must be at least 1 character.");
		}

		ValidateKeyMaterial(options, Fail);

		if (options.FileTransferRoot is not null && !Path.IsPathFullyQualified(options.FileTransferRoot))
		{
			Fail("FileTransferRoot must be an absolute directory path.");
		}

		if (options.SessionLogDirectory is not null && string.IsNullOrWhiteSpace(options.SessionLogDirectory))
		{
			Fail("SessionLogDirectory must not be blank; leave it unset to disable session logs.");
		}
		else if (options.SessionLogDirectory is not null && (options.SessionLogDirectory.Contains('\0', StringComparison.Ordinal) || !Path.IsPathFullyQualified(options.SessionLogDirectory)))
		{
			Fail("SessionLogDirectory must be an absolute directory path.");
		}

		// A recording receives the device text as the device printed it, so it cannot run beside output that is redacted.
		if (options.RedactCommandOutput && !string.IsNullOrWhiteSpace(options.SessionLogDirectory))
		{
			Fail(RECORDING_WITH_REDACTION_MESSAGE);
		}

		foreach (string problem in options.ToSessionPoolOptions().Validate())
		{
			Fail(problem);
		}

		for (int index = 0; index < options.SecretLinePatterns.Count; index++)
		{
			if (!IsValidPattern(options.SecretLinePatterns[index]))
			{
				Fail($"SecretLinePatterns[{index}] is not a valid regular expression.");
			}
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	private static void ValidatePositive(TimeSpan value, string property, Action<string> fail)
	{
		if (value <= TimeSpan.Zero || value > TimeSpan.FromMilliseconds(int.MaxValue))
		{
			fail($"{property} must be positive and at most int.MaxValue milliseconds.");
		}
	}

	private static void ValidateKeyMaterial(NetTillerOptions options, Action<string> fail)
	{
		if (options.PrivateKey is not null && string.IsNullOrWhiteSpace(options.PrivateKey))
		{
			fail("PrivateKey must not be blank; leave it unset when key authentication is not used.");
		}

		if (options.PrivateKeyPath is not null && string.IsNullOrWhiteSpace(options.PrivateKeyPath))
		{
			fail("PrivateKeyPath must not be blank; leave it unset when key authentication is not used.");
		}

		if (!string.IsNullOrEmpty(options.PrivateKeyPassphrase)
			&& string.IsNullOrWhiteSpace(options.PrivateKey)
			&& string.IsNullOrWhiteSpace(options.PrivateKeyPath))
		{
			fail("PrivateKeyPassphrase is set but neither PrivateKey nor PrivateKeyPath is.");
		}
	}

	private static bool IsValidPattern(string? pattern)
	{
		if (string.IsNullOrWhiteSpace(pattern))
		{
			return false;
		}

		try
		{
			_ = new Regex(pattern, RegexOptions.CultureInvariant, _patternTimeout);
			return true;
		}
		catch (ArgumentException)
		{
			return false;
		}
	}
}
