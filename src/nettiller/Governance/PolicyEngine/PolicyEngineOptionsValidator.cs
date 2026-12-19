// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// Validates <see cref="PolicyEngineOptions"/>.
/// </summary>
/// <remarks>
/// <para>
/// All failures are reported together, the limits and the default effect first and then each rule in order. A message names the option, or the rule and the list and the pattern by position, and its limit; it never shows a value, a pattern or a reason code, because a pattern can name a host or hold a
/// secret and the parser of a regular expression quotes it.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<PolicyEngineOptions>, so it is not actually unused.")]
internal sealed class PolicyEngineOptionsValidator : IValidateOptions<PolicyEngineOptions>
{
	// The limits of the names that the core takes: an operation name has at most 64 characters and a protocol key at most 32.
	private const int MAX_OPERATION_NAME_LENGTH = 64;

	private const int MAX_PROTOCOL_LENGTH = 32;

	private static readonly TimeSpan _matchTimeoutLimit = TimeSpan.FromSeconds(5);

	// A pattern is only checked for what it is, so the time of a match, which is itself checked, is not what it is compiled with here.
	private static readonly TimeSpan _compileTimeout = TimeSpan.FromSeconds(1);

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, PolicyEngineOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("PolicyEngineOptions instance is null.");
		}

		List<string> failures = [];

		bool lengthIsValid = options.MaxPatternLength is >= 1 and <= PolicyEngineOptions.MAX_PATTERN_LENGTH_LIMIT;
		if (!lengthIsValid)
		{
			failures.Add($"MaxPatternLength must be from 1 to {PolicyEngineOptions.MAX_PATTERN_LENGTH_LIMIT}.");
		}

		if (options.MatchTimeout <= TimeSpan.Zero || options.MatchTimeout > _matchTimeoutLimit)
		{
			failures.Add("MatchTimeout must be greater than zero and at most five seconds.");
		}

		if (options.DefaultEffect is not (PolicyEffect.Allow or PolicyEffect.Deny))
		{
			failures.Add("DefaultEffect must be Allow or Deny.");
		}

		// A limit that is not valid fails the start by itself; the patterns are then held to the largest limit there is, so that they do not add a failure for each pattern.
		int maxLength = lengthIsValid ? options.MaxPatternLength : PolicyEngineOptions.MAX_PATTERN_LENGTH_LIMIT;
		for (int index = 0; index < options.Rules.Count; index++)
		{
			ValidateRule(index, options.Rules[index], maxLength, options.IgnoreCase, failures);
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	private static void ValidateRule(int index, PolicyRule? rule, int maxLength, bool ignoreCase, List<string> failures)
	{
		string at = $"Rules[{index}]";
		if (rule is null)
		{
			failures.Add($"{at} is null.");
			return;
		}

		if (rule.Effect is not { } effect)
		{
			failures.Add($"{at}.Effect is required.");
		}
		else if (!Enum.IsDefined(effect))
		{
			failures.Add($"{at}.Effect is not a defined effect.");
		}

		if (rule.ReasonCode is not null && !IsReasonCode(rule.ReasonCode))
		{
			failures.Add($"{at}.ReasonCode is not a reason code: it needs one to 64 characters of lowercase letters and digits, starting with a letter, with a single '.', '-' or '_' between runs.");
		}

		ValidateNames(at, "Roles", rule.Roles, failures);
		ValidateNames(at, "DeviceTypes", rule.DeviceTypes, failures);
		ValidatePatterns(at, "Sites", rule.Sites, maxLength, ignoreCase, failures);
		for (int operation = 0; operation < rule.Operations.Count; operation++)
		{
			if (!Enum.IsDefined(rule.Operations[operation]))
			{
				failures.Add($"{at}.Operations[{operation}] is not a defined operation.");
			}
		}

		ValidatePatterns(at, "Commands", rule.Commands, maxLength, ignoreCase, failures);
		for (int access = 0; access < rule.Access.Count; access++)
		{
			if (rule.Access[access] is DeviceOperationAccess.Unspecified || !Enum.IsDefined(rule.Access[access]))
			{
				failures.Add($"{at}.Access[{access}] is not Read, Write, Control or Subscribe.");
			}
		}

		if (rule is TypedOperationRule typed)
		{
			ValidateProtocols(at, typed.Protocols, failures);
			ValidateOperationNames(at, typed.OperationNames, failures);
		}
	}

	private static void ValidateProtocols(string at, List<string> protocols, List<string> failures)
	{
		for (int index = 0; index < protocols.Count; index++)
		{
			string protocol = protocols[index];
			if (string.IsNullOrWhiteSpace(protocol))
			{
				failures.Add($"{at}.Protocols[{index}] is blank.");
			}
			else if (protocol.Length > MAX_PROTOCOL_LENGTH || !char.IsAsciiLetter(protocol[0]) || !protocol.All(static character => char.IsAsciiLetterOrDigit(character) || character == '-'))
			{
				failures.Add($"{at}.Protocols[{index}] is not a protocol key: 1 to {MAX_PROTOCOL_LENGTH} ASCII letters, digits or hyphens that start with a letter.");
			}
		}
	}

	// A pattern with a character that no name has matches nothing, and a rule that denies would be silently off, so it is a fault and not a pattern.
	private static void ValidateOperationNames(string at, List<string> patterns, List<string> failures)
	{
		for (int index = 0; index < patterns.Count; index++)
		{
			string pattern = patterns[index];
			if (string.IsNullOrWhiteSpace(pattern))
			{
				failures.Add($"{at}.OperationNames[{index}] is blank.");
			}
			else if (pattern.Length > MAX_OPERATION_NAME_LENGTH)
			{
				failures.Add($"{at}.OperationNames[{index}] has more than {MAX_OPERATION_NAME_LENGTH} characters.");
			}
			else if (!pattern.All(static character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character is '.' or '-' or '*'))
			{
				failures.Add($"{at}.OperationNames[{index}] can match no operation name: a name has lower-case ASCII letters, digits, dots and hyphens, and a pattern may add stars.");
			}
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Only the refusal of a reason code outside the grammar is caught, and it is turned into a fixed message.")]
	private static bool IsReasonCode(string reasonCode)
	{
		try
		{
			_ = CommandPolicyDecision.Allow(reasonCode);
			return true;
		}
		catch (ArgumentException)
		{
			return false;
		}
	}

	private static void ValidateNames(string at, string list, List<string> names, List<string> failures)
	{
		for (int index = 0; index < names.Count; index++)
		{
			if (string.IsNullOrWhiteSpace(names[index]))
			{
				failures.Add($"{at}.{list}[{index}] is blank.");
			}
		}
	}

	private static void ValidatePatterns(string at, string list, List<string> patterns, int maxLength, bool ignoreCase, List<string> failures)
	{
		for (int index = 0; index < patterns.Count; index++)
		{
			PatternFault fault = RulePatterns.Compile(patterns[index], maxLength, ignoreCase, _compileTimeout, out Regex? _);
			string? failure = fault switch
			{
				PatternFault.None => null,
				PatternFault.Blank => "is null, empty or white space.",
				PatternFault.TooLong => $"has more than {maxLength} characters.",
				PatternFault.Invalid => "is not a valid regular expression.",
				_ => "uses a construct that the linear-time regular expression engine cannot run (a lookaround, a back reference, an atomic group or a conditional).",
			};
			if (failure is not null)
			{
				failures.Add($"{at}.{list}[{index}] {failure}");
			}
		}
	}
}
