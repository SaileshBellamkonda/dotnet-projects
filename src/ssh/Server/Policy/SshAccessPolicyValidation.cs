// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// Says which rules cannot be applied. A rule that would silently match nothing could be a denial that never holds, and
/// one that would match more than it says a grant that was never meant.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshAccessPolicyValidation(string optionsName) : IValidateOptions<SshAccessPolicyOptions>
{
	public ValidateOptionsResult Validate(string? name, SshAccessPolicyOptions options)
	{
		if (name != optionsName)
		{
			return ValidateOptionsResult.Skip;
		}

		return Errors(options) is { Count: > 0 } errors ? ValidateOptionsResult.Fail(errors) : ValidateOptionsResult.Success;
	}

	public static List<string> Errors(SshAccessPolicyOptions options)
	{
		List<string> errors = [];

		foreach (SshSessionAccessRule rule in options.Sessions)
		{
			if (rule is null || !Enum.IsDefined(rule.Kind) || !Enum.IsDefined(rule.Effect) || Blank(rule.UserName))
			{
				errors.Add("A session rule is missing, or has an unknown kind or effect, or a blank user name.");
			}
			else if (rule.Value is { Length: 0 })
			{
				errors.Add("A session rule has an empty value; leave it unset for every one.");
			}
			else if (rule.Value is not null && rule.Kind is SshSessionAccessKind.Login or SshSessionAccessKind.Shell)
			{
				errors.Add("A rule about logging in or a shell takes no value.");
			}
			else if (rule.Value is null && rule.Kind == SshSessionAccessKind.Environment && rule.Effect != SshAccessRuleEffect.Deny)
			{
				errors.Add("A rule that lets a variable through has to name it.");
			}
		}

		foreach (SshForwardingAccessRule rule in options.Forwarding)
		{
			if (rule is null || !Enum.IsDefined(rule.Operation) || !Enum.IsDefined(rule.Effect) || Blank(rule.UserName) || Blank(rule.ProtocolName))
			{
				errors.Add("A forwarding rule is missing, or has an unknown operation or effect, or a blank user or protocol name.");
			}
			else if (rule.Network is not null && SshForwardingAccessRules.Network(rule.Network) is null)
			{
				errors.Add($"'{rule.Network}' is not a network in CIDR form without bits beyond its prefix.");
			}
			else if (rule.Port is < 0 or > ushort.MaxValue)
			{
				errors.Add($"{rule.Port} is not a port.");
			}
		}

		foreach (SshPathAccessRule rule in options.Paths)
		{
			if (rule is null || !Enum.IsDefined(rule.Effect) || Blank(rule.UserName) || !rule.Operations.All(Enum.IsDefined))
			{
				errors.Add("A path rule is missing, or has an unknown effect or operation, or a blank user name.");
			}
			else if (SshPathAccessRules.Names(rule.Folder) is null)
			{
				errors.Add($"'{rule.Folder}' is not an absolute, normalized folder.");
			}
		}

		return errors;
	}

	private static bool Blank(string? name) => name is not null && string.IsNullOrWhiteSpace(name);
}
