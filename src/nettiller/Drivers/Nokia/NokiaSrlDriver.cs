// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Nokia;

/// <summary>
/// Nokia SR Linux driver: a router with a private candidate configuration that outlives the SSH session and is committed explicitly.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see the SR Linux platform description): the two-line prompt with its context line, the removal of the escape sequences that the redrawn prompt prints, the switch to the
/// plain CLI engine, the persistent candidate that the engine discards when a session enters and leaves it, <c>commit stay</c>, <c>save startup</c>, and the command that reads the configuration.
/// </para>
/// <para>
/// <b>One candidate per session.</b> The class adds what data cannot express. <c>enter candidate private</c> is one candidate for all sessions of an account, so a session would discard or commit what
/// another one has staged. Every session therefore enters <c>enter candidate private name nettiller-&lt;random&gt;</c>. The router removes a candidate without uncommitted lines when its session ends; one
/// that a lost connection left with lines stays, and the router keeps a limited number of candidates (ten by default). When a session cannot enter its candidate, the driver reads the candidates and the
/// configuration sessions, clears the <c>nettiller-</c> candidates that no session is on, and tries once more.
/// </para>
/// <para>
/// Serves <c>nokia_srl</c>, over SSH only. SR Linux has no enable mode. Always use absolute paths in generated commands (<c>set / ...</c>, <c>show /version</c>).
/// </para>
/// </remarks>
internal sealed partial class NokiaSrlDriver : DeviceDriver
{
	private const string CANDIDATE_PREFIX = "nettiller-";

	// A driver serves one session, so this names the candidate of one session.
	private readonly string _candidate = CANDIDATE_PREFIX + Guid.NewGuid().ToString("N")[..12];


	/// <summary>Initializes a new instance of the <see cref="NokiaSrlDriver"/> class.</summary>
	public NokiaSrlDriver()
		: base(NokiaSrlPlatform.Descriptor)
	{
	}

	/// <inheritdoc/>
	protected override async ValueTask<string> EnterConfigAsync(DriverContext context, string? command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (command is not null || Descriptor.Config is not { } config)
		{
			return await base.EnterConfigAsync(context, command, cancellationToken).ConfigureAwait(false);
		}

		string enter = $"{config.EnterCommand} name {_candidate}";
		try
		{
			return await base.EnterConfigAsync(context, enter, cancellationToken).ConfigureAwait(false);
		}
		catch (DeviceModeException)
		{
			if (!await ClearAbandonedCandidatesAsync(context, cancellationToken).ConfigureAwait(false))
			{
				throw;
			}

			return await base.EnterConfigAsync(context, enter, cancellationToken).ConfigureAwait(false);
		}
	}

	// The candidates are read before the sessions: a session that enters its candidate in between is then still seen on it.
	private static async ValueTask<bool> ClearAbandonedCandidatesAsync(DriverContext context, CancellationToken cancellationToken)
	{
		string candidates = await SendLineAsync(context, "info from state / system configuration candidate *", [], timeout: null, forceEcho: true, cancellationToken).ConfigureAwait(false);
		string sessions = await SendLineAsync(context, "info from state / system configuration session *", [], timeout: null, forceEcho: true, cancellationToken).ConfigureAwait(false);

		// Without the list of sessions there is no telling which candidate is in use.
		if (ErrorLine().IsMatch(sessions))
		{
			return false;
		}

		HashSet<string> inUse = [.. SessionCandidate().Matches(sessions).Select(static match => match.Groups["name"].Value)];
		bool cleared = false;
		foreach (Match match in ListedCandidate().Matches(candidates))
		{
			string name = match.Groups["name"].Value;
			if (!inUse.Contains(name))
			{
				_ = await SendLineAsync(context, $"tools system configuration candidate {name} clear", [], timeout: null, cancellationToken: cancellationToken).ConfigureAwait(false);
				cleared = true;
			}
		}

		return cleared;
	}

	[GeneratedRegex(@"^[ \t]*candidate[ \t]+(?<name>nettiller-[0-9a-f]+)[ \t]*\{", RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
	private static partial Regex ListedCandidate();

	[GeneratedRegex(@"^[ \t]*name[ \t]+(?<name>nettiller-[0-9a-f]+)[ \t\r]*$", RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
	private static partial Regex SessionCandidate();

	[GeneratedRegex(@"^[ \t]*(?:Parsing[ \t]+error|Error):", RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
	private static partial Regex ErrorLine();
}
