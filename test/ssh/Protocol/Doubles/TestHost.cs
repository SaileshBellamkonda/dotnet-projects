// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>The calls the tests share: what a host does at start, and reading what a container holds.</summary>
internal static class TestHost
{
	/// <summary>The owner name of the verbs of the tests.</summary>
	public const string OWNER = "Contoso.Ssh.Extension";

	/// <summary>The owner name of a second package.</summary>
	public const string OTHER_OWNER = "Fabrikam.Ssh.Extension";

	/// <summary>Runs the check a host runs at start.</summary>
	public static void Start(IServiceProvider provider) => provider.GetRequiredService<IStartupValidator>().Validate();

	public static ISshFeatureCatalog Catalog(IServiceProvider provider) => provider.GetRequiredService<ISshFeatureCatalog>();

	public static ISshRegistry Registry(IServiceProvider provider) => provider.GetRequiredService<ISshRegistry>();

	public static SshLimits Limits(IServiceProvider provider) => provider.GetRequiredService<IOptionsMonitor<SshLimits>>().Get(Options.DefaultName);
}
