// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the harness drives the experimental operation runner

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// The endpoint contract with the policy engine of this package.
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The base class disposes the harness of each scenario.")]
public sealed class PolicyEngineEndpointContractTests : EndpointContractTests
{
	protected override ValueTask<IEndpointContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IEndpointContractHarness>(new Harness());

	private sealed class Harness : MemoryLineEndpointContractHarness
	{
		private ServiceProvider? _policies;

		// The engine alone, without the recording policy of the other runners.
		public override ICommandPolicy? PolicyDenyingWrites => field ??= BuildPolicyDenyingWrites();

		public override async ValueTask DisposeAsync()
		{
			await base.DisposeAsync().ConfigureAwait(false);
			if (_policies is not null)
			{
				await _policies.DisposeAsync().ConfigureAwait(false);
			}
		}

		private ICommandPolicy BuildPolicyDenyingWrites()
		{
			ServiceCollection services = new();
			PolicyRule rule = new() { Effect = PolicyEffect.Deny };
			rule.Access.Add(DeviceOperationAccess.Write);
			_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
			_ = services.AddNetTiller(static options => options.DeviceType = "generic")
				.ConfigureGovernance(governance => governance.AddPolicyEngine().UpdatePolicyEngine(options => options.Rules.Add(rule)));
			_policies = services.BuildServiceProvider();
			return _policies.GetServices<ICommandPolicy>().Single();
		}
	}
}
