// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Extension methods on the observability scope that let a package (or the host) give the client a sink for the transcripts of its sessions, and take one away again.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IObservabilityBuilder"/>, the scope that <see cref="FeatureScopeExtensions.ConfigureObservability"/> opens. A sink registered here receives the transcript of every session that the
/// client of the credential domain opens (see <see cref="ISessionTranscriptSink"/> for the contract of a sink). A keyed builder registers the sink for its own domain only; the default builder registers it for every domain, as the
/// structured output parsers are. The client of a keyed domain therefore writes to the sinks of the default builder and to those of its own key, the shared ones first.
/// </para>
/// <para>
/// <b>One sink of each type.</b> A domain keeps one sink of each type, so a verb of a package that is called once for each credential domain, and creates its sink again each time, writes one transcript and not one for each domain. Adding
/// a sink whose type is already registered for the same key does nothing, whichever overload added the first. To record to two places with the same class, give each its own class (a sealed class cannot be told apart by its
/// settings). Sinks are identified by their type, so the <c>Remove</c> verbs remove the sink of a type for the key of the builder, whichever overload added it.
/// </para>
/// <para>
/// <b>What the client does with them.</b> Without a sink the client does what it always did: no transcript, or the files of <see cref="NetTillerOptions.SessionLogDirectory"/> when that is set. A lone sink is handed to the
/// sessions as it is, so it keeps the contract of a sink of a session: a sink that fails or is too slow ends the session once with the fixed failure of the transcript. Several sinks are handed over as one composite that
/// opens, appends to and disposes them all concurrently and in registration order, within nine tenths of <see cref="NetTillerOptions.SessionCloseTimeout"/> for each call, so the waits do not add up and the composite answers
/// before the session gives up on it. A sink of the composite that throws, reports a fault or misses that time is left out for the rest of the session (one Warning names the step and the type of the exception, never its text),
/// and the other sinks go on; the session fails only when no sink is left. A <see cref="NetTillerOptions.SessionLogDirectory"/> is a sink of the composite, so a sink that a package adds never turns the files off, and, the other way round, a
/// directory that cannot be written no longer fails the calls of a domain that has a sink of a package. The sinks receive the text already scrubbed of the secrets of the session.
/// </para>
/// <para>
/// <b>Scope: the credential domain.</b> Every verb of this class records itself in the feature log (<see cref="FeatureCatalog"/>) on the transcript-sink seam, for the credential domain of the builder (the default builder is the default
/// domain), under the owner of NetTiller.Core, with a key that holds the kind and the name of the type (<c>transcript-sink.MySink</c>).
/// </para>
/// <para>
/// <b>The file sink of the session log directory.</b> The files of <see cref="NetTillerOptions.SessionLogDirectory"/> are a default group of NetTiller.Core: the first <c>AddNetTiller</c> for a credential domain adds the sink for that domain
/// (<see cref="AddFileTranscriptSink"/>), and <see cref="RemoveFileTranscriptSink"/>, or <c>RemoveDefaults</c>, takes it away again. The sink is recorded under the fixed key <c>file-transcript-sink</c>, which no sink added by type or by
/// instance can have, and it is not a registration of <see cref="ISessionTranscriptSink"/>: it is made from the options of the domain when the client of the domain is made, and only when the options name a directory, so the group
/// is present without a directory and writes nothing. It is independent of the sinks added by type or by instance: <see cref="RemoveTranscriptSink{T}"/> of the type <see cref="FileSessionTranscriptSink"/> removes a sink that a package registered with its own directory, never this one.
/// </para>
/// </remarks>
public static class TelemetryBuilderExtensions
{
	/// <summary>The key, on the transcript-sink seam, of the file sink that writes the session log directory of the options.</summary>
	internal const string FILE_TRANSCRIPT_SINK = "file-transcript-sink";

	/// <summary>The kind in the key of a transcript sink.</summary>
	private const string TRANSCRIPT_SINK = "transcript-sink";

	/// <summary>Adds <typeparamref name="T"/> to the sinks for the transcripts of this credential domain.</summary>
	/// <typeparam name="T">The sink implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The observability scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A keyed builder registers the sink for its service key, so it receives the sessions of that domain only; the default builder registers it without a key, and it receives the sessions of every domain. The sink is
	/// registered once for a key: adding the same type again, as a type or as an instance, changes nothing. See <see cref="TelemetryBuilderExtensions"/> for what the client does with several sinks.
	/// </para>
	/// <para>
	/// A transcript holds the text as the device printed it, so the client of a domain with
	/// <see cref="NetTillerOptions.RedactCommandOutput"/> on is refused with an <see cref="InvalidOperationException"/> when
	/// it is made and a sink reaches it; the same holds for a sink that the host registered in the container itself.
	/// </para>
	/// </remarks>
	public static IObservabilityBuilder AddTranscriptSink<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this IObservabilityBuilder builder)
		where T : class, ISessionTranscriptSink
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (!FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.TRANSCRIPT_SINK, FeatureOperations.KeyOf(builder, FeatureSeams.TRANSCRIPT_SINK, TRANSCRIPT_SINK, typeof(T)), FeatureScope.Domain)
			|| SinkRegistrations.Holds(builder.Services, typeof(ISessionTranscriptSink), builder.Name, typeof(T)))
		{
			return builder;
		}

		if (builder.Name is null)
		{
			builder.Services.AddSingleton<ISessionTranscriptSink, T>();
		}
		else
		{
			builder.Services.AddKeyedSingleton<ISessionTranscriptSink, T>(builder.Name);
		}

		return builder;
	}

	/// <summary>Adds an instance to the sinks for the transcripts of this credential domain.</summary>
	/// <param name="builder">The observability scope builder.</param>
	/// <param name="sink">The sink; the container does not dispose it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="sink"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The domains and the rule of one sink of each type are those of <see cref="AddTranscriptSink{T}"/>: adding a second instance of a type that is registered for the key does nothing, and the first one stays. The instance
	/// is shared by every session of every domain it serves, so it must be safe for concurrent calls.
	/// </para>
	/// <para>
	/// A sink cannot be combined with <see cref="NetTillerOptions.RedactCommandOutput"/>: see <see cref="AddTranscriptSink{T}"/>.
	/// </para>
	/// </remarks>
	public static IObservabilityBuilder AddTranscriptSink(this IObservabilityBuilder builder, ISessionTranscriptSink sink)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(sink);

		if (!FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.TRANSCRIPT_SINK, FeatureOperations.KeyOf(builder, FeatureSeams.TRANSCRIPT_SINK, TRANSCRIPT_SINK, sink.GetType()), FeatureScope.Domain)
			|| SinkRegistrations.Holds(builder.Services, typeof(ISessionTranscriptSink), builder.Name, sink.GetType()))
		{
			return builder;
		}

		if (builder.Name is null)
		{
			builder.Services.AddSingleton(sink);
		}
		else
		{
			builder.Services.AddKeyedSingleton(builder.Name, sink);
		}

		return builder;
	}

	/// <summary>Removes <typeparamref name="T"/> from the sinks for the transcripts of this credential domain.</summary>
	/// <typeparam name="T">The sink implementation.</typeparam>
	/// <param name="builder">The observability scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Every registration of the sink type for the service key of the builder is removed, whether it was added as a type or as an instance and whoever made it: the default builder removes the sink of every domain, a keyed
	/// builder the sink of its own domain only. Removing a sink that is not there is information, not a problem. The other sinks keep their order.
	/// </para>
	/// </remarks>
	public static IObservabilityBuilder RemoveTranscriptSink<T>(this IObservabilityBuilder builder)
		where T : class, ISessionTranscriptSink
	{
		ArgumentNullException.ThrowIfNull(builder);

		return Remove(builder, typeof(T));
	}

	/// <summary>Removes the sink of the type of an instance from the sinks for the transcripts of this credential domain.</summary>
	/// <param name="builder">The observability scope builder.</param>
	/// <param name="sink">An instance of the type to remove; the sink that was added is removed, whichever instance it is.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="sink"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>The rules are those of <see cref="RemoveTranscriptSink{T}"/>: sinks are identified by their type, as <see cref="AddTranscriptSink(IObservabilityBuilder, ISessionTranscriptSink)"/> identifies them.</para>
	/// </remarks>
	public static IObservabilityBuilder RemoveTranscriptSink(this IObservabilityBuilder builder, ISessionTranscriptSink sink)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(sink);

		return Remove(builder, sink.GetType());
	}

	/// <summary>Adds the file sink that writes the transcripts of this credential domain to the session log directory of its options.</summary>
	/// <param name="builder">The observability scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The sink is a default group: <c>AddNetTiller</c> adds it for the default domain and for each service key it is called with, so this verb is for putting it back after <see cref="RemoveFileTranscriptSink"/>. Adding a sink that is in force
	/// changes nothing and says nothing. The sink is gated by <see cref="NetTillerOptions.SessionLogDirectory"/>: with no directory it writes nothing, and with a directory it writes one file for each session, as that option describes,
	/// failing the session when the file cannot be written if it is the only sink of the domain (see <see cref="TelemetryBuilderExtensions"/> for what happens when there are several).
	/// </para>
	/// <para>
	/// <b>Scope: the credential domain.</b> The default builder adds the sink for the default domain only, and a keyed builder for its own domain only; unlike <see cref="AddTranscriptSink{T}"/>, a call of the default builder does not reach the keyed domains.
	/// The addition is recorded in the feature log on the transcript-sink seam, under the owner of NetTiller.Core, with the key <c>file-transcript-sink</c>.
	/// </para>
	/// </remarks>
	public static IObservabilityBuilder AddFileTranscriptSink(this IObservabilityBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		_ = FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.TRANSCRIPT_SINK, FILE_TRANSCRIPT_SINK, FeatureScope.Domain);
		return builder;
	}

	/// <summary>Removes the file sink that writes the transcripts of this credential domain to the session log directory of its options.</summary>
	/// <param name="builder">The observability scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The default builder removes the sink of the default domain only, and a keyed builder the sink of its own domain only. Removing a sink that is not in force is information, not a problem. The sinks that were added with
	/// <see cref="AddTranscriptSink{T}"/> keep their place, and <see cref="AddFileTranscriptSink"/> puts the sink back.
	/// </para>
	/// <para>
	/// <b>A directory that nothing writes.</b> A transcript is a record, so a directory in <see cref="NetTillerOptions.SessionLogDirectory"/> that no sink writes to is a problem, not a silent loss: while the options of the domain name a directory and the sink
	/// is removed, the validation of the options of that domain fails with fixed text (<c>ValidateOnStart</c> fails the host start; otherwise the first use of the client throws an <see cref="OptionsValidationException"/>). The options are known only
	/// when they are validated, so the verb cannot judge them; the problem goes away when the directory is unset or the sink is added back. This verb is the one that records the removal in the feature log, with the owner of NetTiller.Core and
	/// the key <c>file-transcript-sink</c>.
	/// </para>
	/// </remarks>
	public static IObservabilityBuilder RemoveFileTranscriptSink(this IObservabilityBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NetTillerOptions>, FileTranscriptSinkValidator>());
		_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.TRANSCRIPT_SINK, FILE_TRANSCRIPT_SINK, FeatureScope.Domain);
		return builder;
	}

	// The registrations go first, whatever the log holds, because a host may have registered the type itself; the log then says whether the item was in force.
	private static IObservabilityBuilder Remove(IObservabilityBuilder builder, Type implementation)
	{
		_ = SinkRegistrations.RemoveAll(builder.Services, typeof(ISessionTranscriptSink), builder.Name, implementation);
		_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.TRANSCRIPT_SINK, FeatureOperations.KeyOf(builder, FeatureSeams.TRANSCRIPT_SINK, TRANSCRIPT_SINK, implementation), FeatureScope.Domain);
		return builder;
	}
}
