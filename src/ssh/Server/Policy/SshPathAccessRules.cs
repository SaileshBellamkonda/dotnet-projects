// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>The rules about folders, copied from the options.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshPathAccessRules(IEnumerable<SshPathAccessRule> rules)
{
	private readonly Rule[] _rules =
	[
		.. rules.Select(static rule => new Rule(rule.Effect, Names(rule.Folder)!, [.. rule.Operations], rule.UserName)),
	];

	public SshAuthorizationDecision Decide(SshPathRequest request)
	{
		if (request.User?.UserName is not { Length: > 0 } user || Names(request.Path) is not { } path)
		{
			return SshAuthorizationDecision.Deny;
		}

		bool denied = false;
		bool held = false;
		bool allowed = false;

		foreach (Rule rule in _rules)
		{
			if (!SshAccessRuleMatch.IsFor(rule.UserName, user, rule.Effect))
			{
				continue;
			}

			bool covers = Below(rule.Folder, path);

			// What a rule restricts is not to be deleted or moved, as it is or with a folder above it.
			bool moves = request.Operation == SshPathOperation.Delete
				&& rule.Effect != SshAccessRuleEffect.Allow
				&& (covers || Below(path, rule.Folder));

			if (!moves && !(covers && (rule.Operations.Length == 0 || rule.Operations.Contains(request.Operation))))
			{
				continue;
			}

			denied |= rule.Effect == SshAccessRuleEffect.Deny;
			held |= rule.Effect == SshAccessRuleEffect.RequireApproval;
			allowed |= rule.Effect == SshAccessRuleEffect.Allow;
		}

		return SshAccessRuleMatch.Combine(denied, held, allowed);
	}

	/// <summary>
	/// Gets the names of an absolute, normalized path; <see langword="null"/> for any other, and on Windows for one with a
	/// name that the system reads as another: with <c>\</c> or <c>:</c>, or ending in a dot or a space.
	/// </summary>
	public static string[]? Names(string? path)
	{
		if (path is not ['/', ..] || path.Contains('\0', StringComparison.Ordinal))
		{
			return null;
		}

		string below = path[1..];

		if (below.EndsWith('/'))
		{
			below = below[..^1];
		}

		if (below.Length == 0)
		{
			return [];
		}

		string[] names = below.Split('/');

		return Array.Exists(names, static name => name is "" or "." or ".."
			|| (OperatingSystem.IsWindows() && (name[^1] is '.' or ' ' || name.Contains('\\', StringComparison.Ordinal) || name.Contains(':', StringComparison.Ordinal))))
			? null
			: names;
	}

	// Whether a path is the folder or lies under it, name by name.
	private static bool Below(string[] folder, string[] path)
	{
		StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

		if (path.Length < folder.Length)
		{
			return false;
		}

		for (int index = 0; index < folder.Length; index++)
		{
			if (!string.Equals(folder[index], path[index], comparison))
			{
				return false;
			}
		}

		return true;
	}

	private sealed record Rule(SshAccessRuleEffect Effect, string[] Folder, SshPathOperation[] Operations, string? UserName);
}
