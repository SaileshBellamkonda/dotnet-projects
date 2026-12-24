// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Algorithms.Experimental.MlDsa;

/// <summary>The options whose check at start reports what the platform does not offer.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The options factory makes it.")]
internal sealed class SshPostQuantumOptions;

/// <summary>Asks the platform before the verbs add, and checks at start that the answer still holds.</summary>
/// <remarks>
/// <para>
/// What is offered is settled when a verb runs, so only a platform the host has registered as an instance by then is
/// asked. A platform registered later or through a factory is asked at start: when it lacks what was added, the start
/// fails.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
internal sealed class SshPostQuantumStartup(SshPostQuantumRequests requests, IServiceProvider provider) : IValidateOptions<SshPostQuantumOptions>
{
	/// <summary>Records a verb and says whether it adds its names.</summary>
	public static bool Offers(
		ISshFeatureBuilder builder,
		string algorithm,
		Func<ISshPostQuantumPlatform, bool> supported,
		IReadOnlyList<string> names)
	{
		IServiceCollection services = builder.Services;
		ISshPostQuantumPlatform platform = services
			.LastOrDefault(static service => service.ServiceType == typeof(ISshPostQuantumPlatform) && !service.IsKeyedService)
			?.ImplementationInstance as ISshPostQuantumPlatform ?? SshPostQuantumPlatform.Instance;
		services.TryAddSingleton<ISshPostQuantumPlatform>(SshPostQuantumPlatform.Instance);

		if (services.FirstOrDefault(static service => service.ServiceType == typeof(SshPostQuantumRequests))?.ImplementationInstance
			is not SshPostQuantumRequests recorded)
		{
			recorded = new SshPostQuantumRequests();
			_ = services.AddSingleton(recorded);
			_ = services.AddOptions<SshPostQuantumOptions>().ValidateOnStart();
			services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SshPostQuantumOptions>, SshPostQuantumStartup>());
		}

		bool added = supported(platform);
		recorded.Add(new SshPostQuantumRequest(builder.Name, algorithm, supported, names, added));

		return added;
	}

	public ValidateOptionsResult Validate(string? name, SshPostQuantumOptions options)
	{
		ISshPostQuantumPlatform platform = provider.GetRequiredService<ISshPostQuantumPlatform>();
		ILogger? logger = provider.GetService<ILoggerFactory>()?.CreateLogger(SshPostQuantumLog.CATEGORY);
		List<string> failures = [];

		foreach (SshPostQuantumRequest request in requests.All)
		{
			bool supported = request.Supported(platform);

			if (!request.Added)
			{
				SshPostQuantumLog.NotOffered(logger, request.Algorithm, string.Join(", ", request.Names));
			}
			else if (!supported && Offered(request).Any())
			{
				failures.Add(
					$"The platform has no {request.Algorithm}, but {string.Join(", ", request.Names)} were added. "
					+ $"Register the {nameof(ISshPostQuantumPlatform)} as an instance before the algorithms are added.");
			}
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures.Distinct(StringComparer.Ordinal));
	}

	// The host can have removed them since.
	private IEnumerable<string> Offered(SshPostQuantumRequest request)
	{
		ISshRegistry registry = request.BuilderName is null
			? provider.GetRequiredService<ISshRegistry>()
			: provider.GetRequiredKeyedService<ISshRegistry>(request.BuilderName);

		return registry.PublicKeyAlgorithms.Names.Concat(registry.KeyExchanges.Names).Intersect(request.Names, StringComparer.Ordinal);
	}
}
