// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the builders set the experimental conditions of a rule

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// Builders of the rules, the options, the rule set and the contexts that the tests of the engine judge, so that a test names only what it is about.
/// </summary>
internal static class PolicyRules
{
	/// <summary>The host of a device in the first site.</summary>
	internal const string LONDON_HOST = "r1.lon1.example.net";

	/// <summary>The host of a device in the second site.</summary>
	internal const string NEW_YORK_HOST = "r1.nyc1.example.net";

	/// <summary>Creates a rule.</summary>
	/// <param name="effect">The effect.</param>
	/// <param name="reasonCode">The reason code, or <see langword="null"/> for the code of the effect.</param>
	/// <param name="roles">The roles of the role condition, or <see langword="null"/> for none.</param>
	/// <param name="deviceTypes">The base device types of the device type condition, or <see langword="null"/> for none.</param>
	/// <param name="sites">The host patterns of the site condition, or <see langword="null"/> for none.</param>
	/// <param name="operations">The operations of the operation condition, or <see langword="null"/> for none.</param>
	/// <param name="commands">The command patterns of the command condition, or <see langword="null"/> for none.</param>
	/// <returns>The rule.</returns>
	internal static PolicyRule Rule(
		PolicyEffect effect,
		string? reasonCode = null,
		IReadOnlyList<string>? roles = null,
		IReadOnlyList<string>? deviceTypes = null,
		IReadOnlyList<string>? sites = null,
		IReadOnlyList<DeviceOperationKind>? operations = null,
		IReadOnlyList<string>? commands = null,
		IReadOnlyList<DeviceOperationAccess>? access = null,
		IReadOnlyList<string>? protocols = null,
		IReadOnlyList<string>? operationNames = null)
	{
		PolicyRule rule = protocols is null && operationNames is null ? new PolicyRule { Effect = effect, ReasonCode = reasonCode } : new TypedOperationRule { Effect = effect, ReasonCode = reasonCode };
		rule.Roles.AddRange(roles ?? []);
		rule.DeviceTypes.AddRange(deviceTypes ?? []);
		rule.Sites.AddRange(sites ?? []);
		rule.Operations.AddRange(operations ?? []);
		rule.Commands.AddRange(commands ?? []);
		rule.Access.AddRange(access ?? []);
		if (rule is TypedOperationRule typed)
		{
			typed.Protocols.AddRange(protocols ?? []);
			typed.OperationNames.AddRange(operationNames ?? []);
		}

		return rule;
	}

	/// <summary>
	/// The time one match may run in a test of what the engine decides: the longest the options allow. The limit is elapsed time, which every match reads once however short its text is, so under the default a test on a busy
	/// machine can be answered <c>policy.timeout</c> where it asks for the verdict of a rule.
	/// </summary>
	internal static readonly TimeSpan MATCH_TIMEOUT = TimeSpan.FromSeconds(5);

	/// <summary>Creates the options with rules.</summary>
	/// <param name="rules">The rules.</param>
	/// <returns>The options, with <see cref="MATCH_TIMEOUT"/> and the defaults of everything else.</returns>
	internal static PolicyEngineOptions Options(params IEnumerable<PolicyRule> rules)
	{
		PolicyEngineOptions options = new() { MatchTimeout = MATCH_TIMEOUT };
		options.Rules.AddRange(rules);
		return options;
	}

	/// <summary>Creates the rule set of rules, with the defaults of the other options.</summary>
	/// <param name="rules">The rules.</param>
	/// <returns>The rule set.</returns>
	internal static PolicyRuleSet SetOf(params IEnumerable<PolicyRule> rules) => PolicyRuleSet.Create(Options(rules));

	/// <summary>Creates the rule set of rules as a list of what is allowed: the effect of a request that no rule matches is a denial.</summary>
	/// <param name="rules">The rules.</param>
	/// <returns>The rule set, with <see cref="PolicyEngineOptions.DefaultEffect"/> set to <see cref="PolicyEffect.Deny"/>.</returns>
	internal static PolicyRuleSet AllowListOf(params IEnumerable<PolicyRule> rules)
	{
		PolicyEngineOptions options = Options(rules);
		options.DefaultEffect = PolicyEffect.Deny;
		return PolicyRuleSet.Create(options);
	}

	/// <summary>Creates the context of a call.</summary>
	/// <param name="kind">The operation.</param>
	/// <param name="host">The host of the device.</param>
	/// <param name="deviceType">The base device type.</param>
	/// <param name="actor">The actor, or <see langword="null"/> for an anonymous caller.</param>
	/// <param name="transport">The name of the session protocol of the domain.</param>
	/// <param name="approvedReasonCodes">The codes that the approval hooks confirmed, or <see langword="null"/> for none.</param>
	/// <returns>The context.</returns>
	internal static PolicyContext Context(
		DeviceOperationKind kind = DeviceOperationKind.SendCommand,
		string host = LONDON_HOST,
		string deviceType = "cisco_ios",
		OperationActor? actor = null,
		string? transport = "ssh",
		IReadOnlyList<string>? approvedReasonCodes = null,
		DeviceOperationAccess access = DeviceOperationAccess.Unspecified,
		string? protocol = null,
		string? operationName = null) =>
		new()
		{
			Kind = kind,
			Host = host,
			Port = 22,
			DeviceType = deviceType,
			Identity = $"{host}:22",
			TransportName = transport,
			Actor = actor,
			ApprovedReasonCodes = approvedReasonCodes ?? [],
			Access = access,
			Protocol = protocol,
			OperationName = operationName,
		};

	/// <summary>Creates an actor with roles.</summary>
	/// <param name="roles">The roles.</param>
	/// <returns>The actor, with a fixed identity.</returns>
	internal static OperationActor Actor(params IEnumerable<string> roles) => new("alice", roles);
}
