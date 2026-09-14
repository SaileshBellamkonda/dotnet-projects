// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <content>The first prompt with its post-login banner, and the two probes that tell virtual domains and refuse a release of FortiOS that the driver does not support.</content>
internal sealed partial class FortinetDriver
{
	private const int MATCH_TIMEOUT_MS = 5000;

	// The line a post-login banner waits on: the whole line, at the end of the text, so a banner or a listing that only holds the words is not answered. Blanks may follow it.
	private const string BANNER_QUESTION_PATTERN = @"(?<![^\r\n])\(Press 'a' to accept\):[ \t]*\z";

	// A key press: the letter and a lone carriage return, without the line feed that the Enter sequence of the platform would add.
	private const string BANNER_ANSWER = "a\r";

	private const string VIRTUAL_DOMAIN_PROBE_COMMAND = "get system status | grep Virtual";

	private const string RELEASE_PROBE_COMMAND = "get system status | grep Version";

	private const string RELEASE_LABEL = "Version: ";

	private const string UNSUPPORTED_RELEASE_MESSAGE = "The FortiOS release reported by the device is not supported. The driver supports the releases 6, 7 and 8.";

	// FortiOS documents the console output setting from 6.0 on, and 8 is the newest release there is to go by.
	private const int OLDEST_RELEASE = 6;

	private const int NEWEST_RELEASE = 8;

	// The rows of the status reply that state whether virtual domains are on. "Virtual domains status" counts domains and "Current virtual domain" shows with them off, so neither is one.
	private static readonly string[] _virtualDomainRows = ["Virtual domain configuration:"];

	/// <summary>Reads up to the first prompt and accepts the post-login banner on the way.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceReadTimeoutException">No prompt came, or none followed the answer to the banner.</exception>
	private static async ValueTask AwaitFirstPromptAsync(DriverContext context, CancellationToken cancellationToken)
	{
		TimeSpan wait = context.Descriptor.Timing.PreparationTimeout;
		DriverReadResult first = await context.ReadUntilAsync(
			new DriverRead { Patterns = [new ReadPattern { Pattern = BANNER_QUESTION_PATTERN, Role = ReadPatternRole.Expect }], EndsAtPrompt = true, Timeout = wait },
			cancellationToken).ConfigureAwait(false);
		RequireComplete(context, first);

		// Judged on the text and not on what ended the read: a banner line that looks like a prompt can arrive together with the question.
		if (!BannerQuestionRegex().IsMatch(first.Text))
		{
			return;
		}

		await context.WriteAsync(BANNER_ANSWER, cancellationToken).ConfigureAwait(false);
		RequireComplete(context, await context.ReadUntilAsync(DriverRead.ToPrompt(wait), cancellationToken).ConfigureAwait(false));
	}

	/// <summary>Asks the device whether virtual domains are enabled, and refuses a release of FortiOS that the driver does not support.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceUnsupportedException">The release is not 6, 7 or 8, or cannot be read; nothing was changed.</exception>
	private async ValueTask ProbeAsync(DriverContext context, CancellationToken cancellationToken)
	{
		string domains = await SendAsync(context, VIRTUAL_DOMAIN_PROBE_COMMAND, cancellationToken).ConfigureAwait(false);
		string release = await SendAsync(context, RELEASE_PROBE_COMMAND, cancellationToken).ConfigureAwait(false);

		if (!IsSupportedRelease(release))
		{
			throw new DeviceUnsupportedException(UNSUPPORTED_RELEASE_MESSAGE);
		}

		_virtualDomains = HasVirtualDomains(domains);
	}

	/// <summary>Determines whether the reply to the virtual domain probe says that virtual domains are enabled.</summary>
	/// <param name="reply">The reply, with its prompt.</param>
	/// <returns><see langword="true"/> when the reply reports virtual domains.</returns>
	private static bool HasVirtualDomains(string reply)
	{
		foreach (string line in reply.Split('\n'))
		{
			ReadOnlySpan<char> row = line.AsSpan().Trim();
			foreach (string label in _virtualDomainRows)
			{
				if (row.StartsWith(label, StringComparison.Ordinal))
				{
					return row[label.Length..].TrimStart() is not "disable";
				}
			}
		}

		return false;
	}

	/// <summary>Determines whether the release the reply to the release probe reports is one the driver supports.</summary>
	/// <param name="reply">The reply, with its prompt.</param>
	/// <returns><see langword="true"/> when the reply has a row with the release and the row names supported releases only.</returns>
	private static bool IsSupportedRelease(string reply)
	{
		foreach (string line in reply.Split('\n'))
		{
			// Only the start of the row tells it from the other rows that hold the word, such as the one of the time zone database.
			ReadOnlySpan<char> row = line.AsSpan().TrimStart('\r');
			if (row.StartsWith(RELEASE_LABEL, StringComparison.Ordinal))
			{
				return NamesSupportedReleasesOnly(row);
			}
		}

		return false;
	}

	/// <summary>Determines whether a row of the release probe names at least one release, and no release the driver does not support.</summary>
	/// <param name="row">The row that carries the release label.</param>
	/// <returns><see langword="true"/> when every release on the row is 6, 7 or 8.</returns>
	private static bool NamesSupportedReleasesOnly(ReadOnlySpan<char> row)
	{
		bool named = false;
		foreach (ValueMatch match in ReleaseTokenRegex().EnumerateMatches(row))
		{
			ReadOnlySpan<char> token = row.Slice(match.Index, match.Length);
			if (!int.TryParse(token[1..token.IndexOf('.')], NumberStyles.None, CultureInfo.InvariantCulture, out int major) || major is < OLDEST_RELEASE or > NEWEST_RELEASE)
			{
				return false;
			}

			named = true;
		}

		return named;
	}

	[GeneratedRegex(BANNER_QUESTION_PATTERN, RegexOptions.CultureInvariant, MATCH_TIMEOUT_MS)]
	private static partial Regex BannerQuestionRegex();

	// A release name has a major and a minor number: a "v7" on its own is not taken for one, so a row with nothing else places no release.
	[GeneratedRegex(@"\bv[0-9]+\.[0-9]", RegexOptions.CultureInvariant, MATCH_TIMEOUT_MS)]
	private static partial Regex ReleaseTokenRegex();
}
