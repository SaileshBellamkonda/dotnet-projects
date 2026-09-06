// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Builds the transcript sink of a credential domain from the sinks that were registered for it.
/// </summary>
/// <remarks>
/// <para>
/// The sinks of a domain are those registered without a key (a package is added once and serves every domain) followed by those registered for the key of the domain, each in registration order, with one sink of each type: the
/// same type reached through both lists counts once, the one registered first. Nothing registered gives <see langword="null"/>, and the client then does what it always did (the files of the session log directory, or none).
/// One sink is handed over as it is; several are handed over as a <see cref="CompositeSessionTranscriptSink"/>. When a sink is registered and the options name a session log directory, the file sink of the directory is one
/// more member, after the others, and it is not compared with them: a plugin may register a file sink of its own for another directory. The file sink of the directory is a default group
/// (<see cref="TelemetryBuilderExtensions.AddFileTranscriptSink"/>), so it is a member only for a credential domain in which the group is in force: a domain whose sink was removed has the sinks that were registered and no
/// file member, and a directory in its options fails the validation of the options (<see cref="TelemetryBuilderExtensions.RemoveFileTranscriptSink"/>), so the client of such a domain is never made.
/// </para>
/// </remarks>
internal static class TranscriptSinkServices
{
	/// <summary>Creates the transcript sink of a credential domain.</summary>
	/// <param name="provider">The service provider of the application.</param>
	/// <param name="key">The service key of the domain, or <see langword="null"/> for the default domain.</param>
	/// <param name="options">The options of the domain.</param>
	/// <param name="timeProvider">The clock of the composite and of the file names.</param>
	/// <param name="logger">The logger of the client, or <see langword="null"/>.</param>
	/// <returns>The sink to hand to every session, or <see langword="null"/> when no sink was registered.</returns>
	internal static ISessionTranscriptSink? Resolve(IServiceProvider provider, string? key, NetTillerOptions options, TimeProvider timeProvider, ILogger? logger)
	{
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(timeProvider);

		List<ISessionTranscriptSink> sinks = [];
		AddNewTypes(sinks, provider.GetServices<ISessionTranscriptSink>());
		if (key is not null)
		{
			AddNewTypes(sinks, provider.GetKeyedServices<ISessionTranscriptSink>(key));
		}

		if (sinks.Count == 0)
		{
			return null;
		}

		FileSessionTranscriptSink? files = HoldsFileSink(provider, key) ? NetTillerClient.CreateTranscriptSink(options, timeProvider, logger) : null;
		if (files is not null)
		{
			sinks.Add(files);
		}

		return sinks.Count == 1 ? sinks[0] : new CompositeSessionTranscriptSink(sinks, timeProvider, options.SessionCloseTimeout, logger);
	}

	// The group is in force for a domain when the feature log says so; a container whose log holds nothing of the group has not applied it, and the files stay off.
	private static bool HoldsFileSink(IServiceProvider provider, string? key) =>
		provider.GetService<FeatureLog>()?.InForce(FeatureSeams.TRANSCRIPT_SINK, TelemetryBuilderExtensions.FILE_TRANSCRIPT_SINK, FeatureScope.Domain, key) is not null;

	private static void AddNewTypes(List<ISessionTranscriptSink> sinks, IEnumerable<ISessionTranscriptSink> candidates)
	{
		foreach (ISessionTranscriptSink candidate in candidates)
		{
			Type type = candidate.GetType();
			if (!sinks.Exists(sink => sink.GetType() == type))
			{
				sinks.Add(candidate);
			}
		}
	}
}
