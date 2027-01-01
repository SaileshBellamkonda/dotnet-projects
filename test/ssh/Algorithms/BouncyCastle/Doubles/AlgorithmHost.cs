// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.BouncyCastle.Doubles;

/// <summary>A registry with the algorithms of the package, as a host gets one.</summary>
internal static class AlgorithmHost
{
	public const string OWNER = "test";

	/// <summary>Builds the services with both verbs of the package.</summary>
	public static ServiceProvider Create(Action<ISshAlgorithmsBuilder>? more = null)
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope =>
		{
			scope.AddBouncyCastleAlgorithms(OWNER).AddBouncyCastleSha1KeyExchanges(OWNER);
			more?.Invoke(scope);
		});

		return services.BuildServiceProvider();
	}

	public static ISshRegistry Registry(ServiceProvider provider) => provider.GetRequiredService<ISshRegistry>();

	public static ISshKeyExchangeAlgorithm KeyExchange(ServiceProvider provider, string name) =>
		Registry(provider).KeyExchanges.TryGet(name, out ISshKeyExchangeAlgorithm? algorithm)
			? algorithm
			: throw new InvalidOperationException(name + " is not registered.");
}
