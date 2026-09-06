// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Fails the validation of the options of a credential domain that names a session log directory after the file transcript sink was removed for that domain.
/// </summary>
/// <param name="log">The feature log of the container.</param>
/// <remarks>
/// <para>
/// The file transcript sink is the only writer of <see cref="NetTillerOptions.SessionLogDirectory"/>, and a transcript is a record: a directory that no sink writes to would lose the record without a word. Whether that is the case
/// depends on the options, which are known only when they are validated, so the check is a validator of the options and not a finding that a verb writes when it is called. The validator reads the feature log when it runs, so
/// adding the sink back clears the problem at the next validation.
/// </para>
/// <para>
/// A domain is judged only when the log records that its sink was removed: the options of a name that never had the sink (no <c>AddNetTiller</c> for it) are not this validator's concern. The failure text is fixed, and the name of the
/// domain, which is a service key the host chose, comes first in brackets as in the other validators of the options. The validator is registered by <see cref="TelemetryBuilderExtensions.RemoveFileTranscriptSink"/>, the one verb that
/// can put a domain in this state.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container as an IValidateOptions.")]
internal sealed class FileTranscriptSinkValidator(FeatureLog log) : IValidateOptions<NetTillerOptions>
{
	/// <summary>The fixed text of the failure.</summary>
	internal const string REMOVED_WITH_DIRECTORY = "SessionLogDirectory is set, but the file transcript sink was removed, so no transcript would be written. Add the sink with AddFileTranscriptSink, or leave SessionLogDirectory unset.";

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, NetTillerOptions options)
	{
		if (options is null || string.IsNullOrWhiteSpace(options.SessionLogDirectory))
		{
			return ValidateOptionsResult.Success;
		}

		string? domain = string.IsNullOrEmpty(name) || string.Equals(name, Options.DefaultName, StringComparison.Ordinal) ? null : name;
		if (!IsRemoved(domain))
		{
			return ValidateOptionsResult.Success;
		}

		return ValidateOptionsResult.Fail(domain is null ? REMOVED_WITH_DIRECTORY : $"[{domain}] {REMOVED_WITH_DIRECTORY}");
	}

	// The sink is removed for a domain when it is not in force there and the log says it was: a domain that the log knows nothing about never had the sink, and is not judged.
	private bool IsRemoved(string? domain) =>
		log.InForce(FeatureSeams.TRANSCRIPT_SINK, TelemetryBuilderExtensions.FILE_TRANSCRIPT_SINK, FeatureScope.Domain, domain) is null
		&& log.History.Any(record => record.Scope == FeatureScope.Domain
			&& string.Equals(record.Seam, FeatureSeams.TRANSCRIPT_SINK, StringComparison.OrdinalIgnoreCase)
			&& string.Equals(record.Key, TelemetryBuilderExtensions.FILE_TRANSCRIPT_SINK, StringComparison.OrdinalIgnoreCase)
			&& string.Equals(record.Domain, domain, StringComparison.Ordinal));
}
