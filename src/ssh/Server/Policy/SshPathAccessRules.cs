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

	public bool GrantsTo(string user) =>
		_rules.Any(rule => rule.Effect != SshAccessRuleEffect.Deny && SshAccessRuleMatch.IsFor(rule.UserName, user, rule.Effect));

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

			bool restricts = rule.Effect != SshAccessRuleEffect.Allow;
			bool covers = Below(rule.Folder, path, restricts);

			// What a rule restricts is not to be deleted or moved, as it is or with a folder above it.
			bool moves = request.Operation == SshPathOperation.Delete
				&& restricts
				&& (covers || Below(path, rule.Folder, restricts));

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

	// Whether a path is the folder or lies under it, name by name. A file system that ignores case, or trailing dots and
	// spaces, can be served from any platform, so a restriction ignores them everywhere.
	private static bool Below(string[] folder, string[] path, bool restricts)
	{
		StringComparison comparison = restricts || OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

		if (path.Length < folder.Length)
		{
			return false;
		}

		for (int index = 0; index < folder.Length; index++)
		{
			bool same = restricts
				? Bare(folder[index]).Equals(Bare(path[index]), comparison)
				: string.Equals(folder[index], path[index], comparison);

			if (!same)
			{
				return false;
			}
		}

		return true;
	}

	// A name of dots and spaces alone is kept as it is, so that none becomes empty, "." or "..".
	private static ReadOnlySpan<char> Bare(string name) =>
		name.AsSpan().TrimEnd(". ") is { IsEmpty: false } bare ? bare : name;

	private sealed record Rule(SshAccessRuleEffect Effect, string[] Folder, SshPathOperation[] Operations, string? UserName);
}
