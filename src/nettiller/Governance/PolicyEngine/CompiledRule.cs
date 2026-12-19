// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// One rule of the engine as it is judged: its effect and code, its specificity, and its conditions with the patterns compiled.
/// </summary>
internal sealed class CompiledRule
{
	/// <summary>The message of a rule that is null or has no effect.</summary>
	internal const string NO_EFFECT_MESSAGE = "A policy rule has no effect.";

	/// <summary>The message of a rule whose effect is not one of the effects.</summary>
	internal const string UNDEFINED_EFFECT_MESSAGE = "A policy rule has an effect that is not defined.";

	private readonly string[] _roles;

	private readonly string[] _deviceTypes;

	private readonly Regex[] _sites;

	private readonly DeviceOperationKind[] _operations;

	private readonly Regex[] _commands;

	private readonly DeviceOperationAccess[] _access;

	private readonly string[] _protocols;

	private readonly Regex[] _operationNames;

	private CompiledRule(PolicyEffect effect, string reasonCode, PolicyRule rule, Regex[] sites, Regex[] commands)
	{
		Effect = effect;
		ReasonCode = reasonCode;
		_roles = [.. rule.Roles];
		_deviceTypes = [.. rule.DeviceTypes];
		_sites = sites;
		_operations = [.. rule.Operations];
		_commands = commands;
		_access = [.. rule.Access];
		TypedOperationRule? typed = rule as TypedOperationRule;
		_protocols = typed is null ? [] : [.. typed.Protocols];
		_operationNames = typed is null ? [] : [.. typed.OperationNames.Select(OperationNameGlob)];
		Specificity = Count(_roles.Length) + Count(_deviceTypes.Length) + Count(_sites.Length) + Count(_operations.Length) + Count(_commands.Length)
			+ Count(_access.Length) + Count(_protocols.Length) + Count(_operationNames.Length);
		Severity = SeverityOf(effect);
	}

	/// <summary>Gets what the rule does with a request that meets its conditions.</summary>
	/// <value>The effect.</value>
	internal PolicyEffect Effect { get; }

	/// <summary>Gets the reason code of a decision of the rule.</summary>
	/// <value>The code of the rule, or the code of its effect.</value>
	internal string ReasonCode { get; }

	/// <summary>Gets the number of conditions the rule has.</summary>
	/// <value>From 0 to 5.</value>
	internal int Specificity { get; }

	/// <summary>Gets how restricting the effect of the rule is.</summary>
	/// <value>2 for a denial, 1 for a request for approval, 0 for an allowance.</value>
	internal int Severity { get; }

	/// <summary>Gets whether the rule has a condition on the command.</summary>
	/// <value><see langword="true"/> when the rule is judged for each command; <see langword="false"/> when it is judged for the request as a whole.</value>
	internal bool HasCommands => _commands.Length > 0;

	/// <summary>Gets how restricting an effect is.</summary>
	/// <param name="effect">The effect.</param>
	/// <returns>2 for a denial, 1 for a request for approval, 0 for an allowance.</returns>
	internal static int SeverityOf(PolicyEffect effect) => effect switch
	{
		PolicyEffect.Deny => 2,
		PolicyEffect.RequireApproval => 1,
		_ => 0,
	};

	/// <summary>Compiles a rule.</summary>
	/// <param name="rule">The rule of the options.</param>
	/// <param name="options">The options, which hold the limits and the case option of the patterns.</param>
	/// <param name="patterns">The list that receives every pattern that is compiled.</param>
	/// <returns>The compiled rule.</returns>
	/// <exception cref="ArgumentException">The rule is null or has no effect, its effect or its reason code is not valid, or a pattern is not valid; the message is fixed text that never repeats the pattern or the code.</exception>
	internal static CompiledRule From(PolicyRule? rule, PolicyEngineOptions options, List<Regex> patterns)
	{
		if (rule?.Effect is not { } effect)
		{
			throw new ArgumentException(NO_EFFECT_MESSAGE, nameof(options));
		}

		if (!Enum.IsDefined(effect))
		{
			throw new ArgumentException(UNDEFINED_EFFECT_MESSAGE, nameof(options));
		}

		string reasonCode = rule.ReasonCode ?? effect switch
		{
			PolicyEffect.Deny => CommandPolicyDecision.DENIED_CODE,
			PolicyEffect.RequireApproval => CommandPolicyDecision.APPROVAL_REQUIRED_CODE,
			_ => CommandPolicyDecision.ALLOWED_CODE,
		};

		// A code outside the grammar is refused here, with the fixed text of the core, and not when a request is judged.
		_ = CommandPolicyDecision.Allow(reasonCode);

		return new CompiledRule(effect, reasonCode, rule, Compile(rule.Sites, options, patterns), Compile(rule.Commands, options, patterns));
	}

	/// <summary>Determines whether a request meets the conditions of the rule that are about the context: the device type, the role, the site and the operation.</summary>
	/// <param name="deviceType">The base device type of the device.</param>
	/// <param name="context">The context of the call, or <see langword="null"/> for a session that has none.</param>
	/// <returns><see langword="true"/> when the request meets them. Without a context the device type is still judged, and a condition on the role, the site or the operation is taken as met by a rule that restricts and as not met by an allowance.</returns>
	internal bool MeetsContext(string deviceType, PolicyContext? context)
	{
		if (_deviceTypes.Length > 0 && !Array.Exists(_deviceTypes, type => string.Equals(type, deviceType, StringComparison.OrdinalIgnoreCase)))
		{
			return false;
		}

		if (_roles.Length == 0 && _sites.Length == 0 && _operations.Length == 0 && _access.Length == 0 && _protocols.Length == 0 && _operationNames.Length == 0)
		{
			return true;
		}

		if (context is null)
		{
			return Effect != PolicyEffect.Allow;
		}

		return HasARole(context.Actor) && (_operations.Length == 0 || Array.IndexOf(_operations, context.Kind) >= 0) && (_sites.Length == 0 || MatchesAny(_sites, context.Host))
			&& HasTheAccess(context) && HasTheProtocol(context.Protocol) && HasTheName(context.OperationName);
	}

	/// <summary>Determines whether a command meets the condition of the rule that is about the command.</summary>
	/// <param name="text">The command, with the white space around it trimmed.</param>
	/// <returns><see langword="true"/> when the rule has no condition on the command, or the command matches one of its patterns.</returns>
	/// <exception cref="RegexMatchTimeoutException">A match ran out of time.</exception>
	internal bool MeetsText(ReadOnlySpan<char> text) => _commands.Length == 0 || MatchesAny(_commands, text);

	private static int Count(int length) => length > 0 ? 1 : 0;

	private static bool MatchesAny(Regex[] patterns, ReadOnlySpan<char> text)
	{
		foreach (Regex pattern in patterns)
		{
			if (pattern.IsMatch(text))
			{
				return true;
			}
		}

		return false;
	}

	private static Regex[] Compile(List<string> source, PolicyEngineOptions options, List<Regex> patterns)
	{
		Regex[] compiled = new Regex[source.Count];
		for (int index = 0; index < compiled.Length; index++)
		{
			PatternFault fault = RulePatterns.Compile(source[index], options.MaxPatternLength, options.IgnoreCase, options.MatchTimeout, out Regex? regex);
			compiled[index] = fault switch
			{
				PatternFault.None => regex!,
				PatternFault.Blank => throw new ArgumentException(RulePatterns.BLANK_MESSAGE, nameof(options)),
				PatternFault.TooLong => throw new ArgumentException($"A policy rule pattern has more than {options.MaxPatternLength} characters.", nameof(options)),
				PatternFault.Invalid => throw new ArgumentException(RulePatterns.INVALID_MESSAGE, nameof(options)),
				_ => throw new ArgumentException(RulePatterns.NOT_LINEAR_TIME_MESSAGE, nameof(options)),
			};
			patterns.Add(compiled[index]);
		}

		return compiled;
	}

	// The glob of the deny list of operations: "*" stays inside one segment of a name, and a trailing ".*" takes the rest.
	private static Regex OperationNameGlob(string pattern)
	{
		bool takesTheRest = pattern.EndsWith(".*", StringComparison.Ordinal);
		string head = Regex.Escape(takesTheRest ? pattern[..^2] : pattern).Replace(@"\*", "[^.]*", StringComparison.Ordinal);
		string tail = takesTheRest ? @"\..+" : string.Empty;
		return new Regex($@"\A{head}{tail}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
	}

	// A call that does not say what it does counts as a write, unless its kind is one that is known to read. The kind of a session that a caller holds (Open) is not one: the engine is asked about such a session only when something is written through it.
	private bool HasTheAccess(PolicyContext context)
	{
		if (_access.Length == 0)
		{
			return true;
		}

		if (context.Access != DeviceOperationAccess.Unspecified)
		{
			return Array.IndexOf(_access, context.Access) >= 0;
		}

		return Array.IndexOf(_access, DeviceOperationAccess.Write) >= 0
			&& context.Kind is not (DeviceOperationKind.GetConfig or DeviceOperationKind.TestConnection or DeviceOperationKind.DetectDeviceType);
	}

	private bool HasTheProtocol(string? protocol) => _protocols.Length == 0 || (protocol is not null && _protocols.Contains(protocol, StringComparer.OrdinalIgnoreCase));

	private bool HasTheName(string? name) => _operationNames.Length == 0 || (name is not null && MatchesAny(_operationNames, name));

	private bool HasARole(OperationActor? actor)
	{
		if (_roles.Length == 0)
		{
			return true;
		}

		if (actor is null)
		{
			return false;
		}

		foreach (string role in _roles)
		{
			if (actor.Roles.Contains(role, StringComparer.Ordinal))
			{
				return true;
			}
		}

		return false;
	}
}
