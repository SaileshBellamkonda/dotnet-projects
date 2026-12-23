// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Audit;

/// <summary>
/// Adds the audit trail to a client or a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshAuditBuilderExtensions
{
	// The trail is one item of the catalog, which these verbs add and remove.
	private const string TRAIL_KEY = "trail";

	/// <summary>Adds the audit trail: events are chained, queued for every sink and handled by the failure policy.</summary>
	/// <remarks>
	/// Sinks are added with their own verb, <c>AddAuditSink</c>. The trail is a singleton <see cref="SshAuditTrail"/> of
	/// the container, keyed by the name of a named builder.
	/// </remarks>
	/// <param name="scope">The governance scope of the builder.</param>
	/// <param name="owner">The name of the caller, under which the registrations are recorded.</param>
	/// <param name="configure">Changes the settings.</param>
	/// <returns>The same scope.</returns>
	/// <exception cref="ArgumentException">Thrown when the scope is <see langword="null"/> or the owner is blank.</exception>
	public static ISshGovernanceBuilder AddAuditTrail(this ISshGovernanceBuilder scope, string owner, Action<SshAuditOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		IServiceCollection services = scope.Services;
		string? name = scope.Name;
		OptionsBuilder<SshAuditOptions> options = services.AddOptions<SshAuditOptions>(name ?? Options.DefaultName);

		if (configure is not null)
		{
			options.Configure(configure);
		}

		foreach (string type in SshAuditTrail.AlwaysRecorded)
		{
			options.Validate(set => !set.ExcludedEventTypes.Contains(type), $"The event type '{type}' is always recorded.");
		}

		options.Validate(
			static set => set.ResumeFrom is null || SshAuditChain.IsHead(set.ResumeFrom),
			"The head to go on from needs a sequence number of at least 1 and a SHA-256 digest.");
		options.ValidateOnStart();

		if (name is null)
		{
			services.TryAddSingleton(static provider => Create(provider, null, provider.GetServices<ISshAuditSink>()));
			services.TryAddSingleton<ISshAuditRecorder>(static provider => provider.GetRequiredService<SshAuditTrail>());
		}
		else
		{
			services.TryAddKeyedSingleton(name, static (provider, key) => Create(provider, (string?)key, provider.GetKeyedServices<ISshAuditSink>(key)));
			services.TryAddKeyedSingleton<ISshAuditRecorder>(name, static (provider, key) => provider.GetRequiredKeyedService<SshAuditTrail>(key));
		}

		return scope.RecordFeature(SshFeatureSeams.AUDIT_TRAIL, TRAIL_KEY, SshFeatureAction.Added, SshFeatureScope.Builder, owner);
	}

	/// <summary>Removes the audit trail; sinks then get events directly, without chain or queue.</summary>
	/// <param name="scope">The governance scope of the builder.</param>
	/// <param name="owner">The name of the caller, under which the removal is recorded.</param>
	/// <returns>The same scope.</returns>
	/// <exception cref="ArgumentException">Thrown when the scope is <see langword="null"/> or the owner is blank.</exception>
	public static ISshGovernanceBuilder RemoveAuditTrail(this ISshGovernanceBuilder scope, string owner)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		_ = scope.RecordFeature(SshFeatureSeams.AUDIT_TRAIL, TRAIL_KEY, SshFeatureAction.Removed, SshFeatureScope.Builder, owner);

		for (int index = scope.Services.Count - 1; index >= 0; index--)
		{
			ServiceDescriptor service = scope.Services[index];

			if ((service.ServiceType == typeof(SshAuditTrail) || service.ServiceType == typeof(ISshAuditRecorder))
				&& (scope.Name is null ? !service.IsKeyedService : service.IsKeyedService && Equals(service.ServiceKey, scope.Name)))
			{
				scope.Services.RemoveAt(index);
			}
		}

		return scope;
	}

	private static SshAuditTrail Create(IServiceProvider provider, string? name, IEnumerable<ISshAuditSink> sinks) => new(
		provider.GetRequiredService<IOptionsMonitor<SshAuditOptions>>().Get(name ?? Options.DefaultName),
		sinks,
		provider.GetService<ILoggerFactory>(),
		provider.GetService<TimeProvider>());
}
