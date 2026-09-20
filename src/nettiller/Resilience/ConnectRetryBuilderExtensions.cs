// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Extension methods on the NetTiller builder that select the connect retry policy of a credential domain and tune its options.
/// </summary>
/// <remarks>
/// <para>
/// NetTiller.Core ships a policy that allows one attempt, so a plain client never repeats a connect. These verbs put the policy of this package in its place (<see cref="UseConnectRetryPolicy(INetTillerBuilder, Action{ConnectRetryOptions}?, bool)"/>),
/// or a policy of the host (<see cref="UseConnectRetryPolicy{T}"/>), and change the options of the package policy (<see cref="UpdateConnectRetry"/>). The policy is an exclusive seam of the credential domain
/// (<see cref="FeatureSeams.CONNECT_RETRY_POLICY"/>): the selection is recorded in the feature log (<see cref="FeatureCatalog"/>) for the credential domain of the builder (the default builder is the default domain), under the owner of this
/// package (the full name of its assembly), with the name of the policy type as the key. A policy of the host emits no retry metric, span event or log unless it reports its repeats itself (<see cref="IConnectRetryPolicy.CreateObserver"/>).
/// </para>
/// </remarks>
public static class ConnectRetryBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Resilience";

	// The finding of an update in a domain that has not selected the policy. The finding that the feature log gives a refused update says that the call changed nothing, which is not so here: the options are changed all the same, so that a selection made later reads them.
	private const string UPDATE_WITHOUT_SELECTION = "There was no selected policy of this package to update, so no update was recorded; the options of the credential domain were changed nevertheless.";

	/// <summary>Uses the connect retry policy of this package for the credential domain of the builder, in place of the policy the domain had.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="configure">Optional options callback. It runs each time the verb is called, in order; it changes the options of the credential domain (<see cref="ConnectRetryOptions"/>). The default of <see cref="ConnectRetryOptions.MaxAttempts"/> is one, the number of attempts a client makes without this package, so selecting the policy without raising it never repeats a connect: set it above one to repeat.</param>
	/// <param name="validateOptionsOnStart">When <see langword="true"/>, invalid options fail application start instead of the first use of the credential domain.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the credential domain.</b> The call removes every <see cref="IConnectRetryPolicy"/> registration of the credential domain of the builder and registers the policy of this package, over the options named by the service
	/// key of the builder (the options without a name for the default builder) and the failure classifiers of the container. A keyed builder registers the policy for its service key only, and a domain never falls back to the policy of
	/// another domain, because the policy reads the options of its own domain. The policy is created once, when the client of the domain is first resolved; the options are read then, and an invalid value fails their validation: without
	/// <paramref name="validateOptionsOnStart"/> that is the first use of the credential domain, with it the application does not start (the options of the domain named by the service key are validated, so a keyed builder fails with the key in the message). The selection is recorded for the credential domain of the builder, and a later selection from the same builder replaces it, which is information and not a problem.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseConnectRetryPolicy(this INetTillerBuilder builder, Action<ConnectRetryOptions>? configure = null, bool validateOptionsOnStart = false)
	{
		ArgumentNullException.ThrowIfNull(builder);

		IServiceCollection services = builder.Services;
		OptionsBuilder<ConnectRetryOptions> options = services.AddOptions<ConnectRetryOptions>(builder.Name ?? Options.DefaultName);
		if (configure is not null)
		{
			_ = options.Configure(configure);
		}

		if (validateOptionsOnStart)
		{
			_ = options.ValidateOnStart();
		}

		AddValidator(services);

		if (builder.Name is null)
		{
			services.RemoveAll<IConnectRetryPolicy>();
			services.AddSingleton<IConnectRetryPolicy>(static provider => CreatePolicy(provider, Options.DefaultName));
		}
		else
		{
			services.RemoveAllKeyed<IConnectRetryPolicy>(builder.Name);
			services.AddKeyedSingleton<IConnectRetryPolicy>(builder.Name, static (provider, serviceKey) => CreatePolicy(provider, (string)serviceKey!));
		}

		FeatureOperations.Select(builder, OWNER, FeatureSeams.CONNECT_RETRY_POLICY, FeatureNames.OfType(typeof(ConnectRetryPolicy)), FeatureScope.Domain);
		return builder;
	}

	/// <summary>Uses <typeparamref name="T"/> as the connect retry policy, in place of the policy the credential domain had.</summary>
	/// <typeparam name="T">The policy implementation; it is created by the container as a singleton, so it must keep no state about a call.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="validateOptionsOnStart">When <see langword="true"/>, the verb registers the validator of the options of this package (<see cref="ConnectRetryOptions"/>) and validates those of the credential domain at application start, so an invalid value fails the start; use it for a policy that reads them.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the credential domain.</b> The call removes every <see cref="IConnectRetryPolicy"/> registration of the credential domain of the builder and registers this one. A keyed builder registers the policy for its
	/// service key only. The policy is read once, when the client of the domain is first resolved. The client keeps the loop and the plain call for one attempt (<see cref="IConnectRetryPolicy.MaxAttempts"/> of one); the policy
	/// only answers its questions. The options of this package (<see cref="ConnectRetryOptions"/>) are read only if the policy chooses to. This form registers no validator for them, unless <paramref name="validateOptionsOnStart"/> is set: then it registers the validator and the application
	/// does not start with an invalid value. The validator is shared by the container, so a call of the other form of this verb registers it as well, and a value is then refused when it is read; when neither happened nothing validates the options of the domain. The selection is recorded for the credential domain of the builder, and a later selection from
	/// the same builder replaces it, which is information and not a problem.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseConnectRetryPolicy<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this INetTillerBuilder builder, bool validateOptionsOnStart = false)
		where T : class, IConnectRetryPolicy
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (validateOptionsOnStart)
		{
			AddValidator(builder.Services);
			_ = builder.Services.AddOptions<ConnectRetryOptions>(builder.Name ?? Options.DefaultName).ValidateOnStart();
		}

		if (builder.Name is null)
		{
			builder.Services.RemoveAll<IConnectRetryPolicy>();
			builder.Services.AddSingleton<IConnectRetryPolicy, T>();
		}
		else
		{
			builder.Services.RemoveAllKeyed<IConnectRetryPolicy>(builder.Name);
			builder.Services.AddKeyedSingleton<IConnectRetryPolicy, T>(builder.Name);
		}

		FeatureOperations.Select(builder, OWNER, FeatureSeams.CONNECT_RETRY_POLICY, FeatureNames.OfType(typeof(T)), FeatureScope.Domain);
		return builder;
	}

	/// <summary>Changes the options of the connect retry policy of this package for the credential domain of the builder.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="configure">The change; it receives the <see cref="ConnectRetryOptions"/> of the credential domain.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the credential domain.</b> The change is applied like every other configuration of the options of the domain (the named options whose name is the service key of the builder), after the changes that were
	/// registered before it, and the options are read once, when the client of the domain is first resolved; a call after that is not seen. An invalid value fails the validation of the options, as it does when it comes from
	/// configuration.
	/// </para>
	/// <para>
	/// The options are those of the policy of this package: the call is recorded as an update of that policy in the credential domain of the builder. When the domain has not selected the policy
	/// (<see cref="UseConnectRetryPolicy(INetTillerBuilder, Action{ConnectRetryOptions}?, bool)"/>), no update is recorded and the call is a problem of the feature log, because nothing would read the options. The change to the options is
	/// registered all the same, so a selection that follows reads it, and the finding says that the options were changed.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UpdateConnectRetry(this INetTillerBuilder builder, Action<ConnectRetryOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		_ = builder.Services.Configure(builder.Name ?? Options.DefaultName, configure);
		string key = FeatureNames.OfType(typeof(ConnectRetryPolicy));
		if (IsSelected(builder, key))
		{
			_ = FeatureOperations.Update(builder, OWNER, FeatureSeams.CONNECT_RETRY_POLICY, key, FeatureScope.Domain);
		}
		else
		{
			_ = builder.RecordFinding(FeatureSeams.CONNECT_RETRY_POLICY, key, FeatureSeverity.Problem, UPDATE_WITHOUT_SELECTION, OWNER);
		}

		return builder;
	}

	// Whether the policy is in force in the credential domain of the builder, matched as the feature log matches an item: the seam and the key without regard to case, the domain exactly.
	private static bool IsSelected(INetTillerBuilder builder, string key) =>
		FeatureRecording.Effective(builder).Any(record =>
			record.Scope == FeatureScope.Domain
			&& string.Equals(record.Seam, FeatureSeams.CONNECT_RETRY_POLICY, StringComparison.OrdinalIgnoreCase)
			&& string.Equals(record.Key, key, StringComparison.OrdinalIgnoreCase)
			&& string.Equals(record.Domain, builder.Name, StringComparison.Ordinal));

	// The validator is shared by every credential domain and is registered once however often a verb is called.
	private static void AddValidator(IServiceCollection services) =>
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ConnectRetryOptions>, ConnectRetryOptionsValidator>());

	// The policy of a credential domain reads the options of that domain, which is why every domain has a registration of its own and a policy that one domain selected never reaches another.
	private static ConnectRetryPolicy CreatePolicy(IServiceProvider provider, string optionsName) =>
		new(provider.GetRequiredService<IOptionsMonitor<ConnectRetryOptions>>().Get(optionsName), provider.GetService<FailureClassifierChain>());
}
