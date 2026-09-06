// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Normalizes device configuration text so that two reads of an unchanged configuration compare and hash as equal.
/// </summary>
/// <remarks>
/// <para>
/// The canonical form is: line terminators unified to <c>\n</c>, trailing whitespace trimmed from every line, volatile
/// lines dropped (timestamps, byte counts, change markers; see <see cref="ConfigNormalizerOptions"/> for extending the
/// list), leading and trailing blank lines dropped, and no final line terminator. The result is what
/// <see cref="ConfigHash"/> hashes; it is deterministic and does not depend on the current culture.
/// </para>
/// <para>
/// Built-in patterns are scoped by platform family (<see cref="ConfigFamilyId"/>), resolved from the device type key (the name of a
/// platform description). A <see langword="null"/> or unrecognized device type applies the
/// patterns of every family, which is safe because each pattern is anchored to a sentinel that only its own platform
/// prints. The instance is immutable and thread safe.
/// </para>
/// <para>
/// Where the family of a device type comes from depends on the instance. An instance made with the public constructor knows the built-in platforms by name and needs no container. The
/// normalizer that the container hands to the client reads the family from the driver registry of the container, so a platform that a host registered with a <see cref="PlatformDescriptor.ConfigFamily"/> is
/// normalized by that family. The rules for the names that no description covers are the same for both (<see cref="ConfigFamilyTable"/>). There is no shared instance that needs no container: a caller that hashes or compares configurations
/// asks the container for the normalizer (<c>ConfigNormalizer</c> is registered by <c>AddNetTiller</c>), so that every hash is made the way the client makes it.
/// </para>
/// <para>
/// A normalizer has no part in the redaction of a snapshot: the client takes the redaction from the rules of its container, so a normalizer that a host registered itself takes no redaction rule out of it.
/// </para>
/// <para>
/// A package can add volatile-line rules of one config family (<see cref="FamilyVolatileLineRule"/>) to the normalizer that the container hands to the client. Such a rule applies to the device types that resolve to its family and to the device
/// types that resolve to <see cref="ConfigFamilyId.All"/>, as a built-in pattern does, and applies whether or not the built-in patterns are in force.
/// </para>
/// <para>
/// Additional patterns, which a caller supplies, are built for the linear-time regular expression engine (<see cref="RegexOptions.NonBacktracking"/>) whenever the pattern allows it, so crafted text cannot
/// make one of them run for long. A pattern with a construct that engine does not support (such as a lookaround or a back reference) runs on the backtracking engine with a match timeout of 500 milliseconds, and a
/// line on which it exceeds that timeout makes <see cref="Normalize(string, string)"/> throw a <see cref="RegexMatchTimeoutException"/>.
/// </para>
/// </remarks>
public sealed class ConfigNormalizer
{
	private const int MAX_CACHED_DEVICE_TYPES = 256;

	private static readonly TimeSpan _matchTimeout = TimeSpan.FromMilliseconds(500);

	private readonly ConfigFamilyTable _families;

	private readonly bool _useBuiltIn;

	private readonly Regex[] _globalPatterns;

	private readonly Dictionary<string, Regex[]> _deviceTypePatterns;

	private readonly (ConfigFamilyId Family, Regex Pattern)[] _familyPatterns;

	private readonly ConcurrentDictionary<string, Regex[]> _resolved = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Initializes a new instance of the <see cref="ConfigNormalizer"/> class.</summary>
	/// <param name="options">The options, or <see langword="null"/> for the built-in patterns only.</param>
	/// <exception cref="ArgumentException">Thrown when an additional pattern is not a valid regular expression.</exception>
	/// <remarks>
	/// The instance knows the built-in rows only: the platforms of the built-in set by name, the built-in patterns, and none of the switches, family rules and stateful scans that a package contributes to a container. Once the rows of the vendors
	/// leave the library, the hash it makes of the configuration of such a platform differs from the hash of the normalizer that the container builds. A test or a caller that must make the hash a client makes takes the normalizer from the container.
	/// </remarks>
	public ConfigNormalizer(ConfigNormalizerOptions? options = null)
		: this(options, ConfigFamilyTable.BuiltIn)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ConfigNormalizer"/> class that reads the family of a device type from a table.</summary>
	/// <param name="options">The options, or <see langword="null"/> for the built-in patterns only.</param>
	/// <param name="families">The table that resolves the family of a device type: the built-in one, or one over the driver registry of a container.</param>
	/// <param name="familyRules">The volatile-line rules of one config family, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentException">Thrown when an additional pattern is not a valid regular expression.</exception>
	internal ConfigNormalizer(ConfigNormalizerOptions? options, ConfigFamilyTable families, IReadOnlyList<FamilyVolatileLineRule>? familyRules = null)
	{
		ArgumentNullException.ThrowIfNull(families);

		_families = families;
		_useBuiltIn = options?.UseBuiltInPatterns ?? true;
		_globalPatterns = options is null ? [] : Compile(options.AdditionalPatterns);
		_familyPatterns = CompileFamilyRules(familyRules);
		_deviceTypePatterns = new Dictionary<string, Regex[]>(StringComparer.OrdinalIgnoreCase);
		if (options is not null)
		{
			foreach (KeyValuePair<string, IList<string>> entry in options.AdditionalPatternsByDeviceType)
			{
				string key = entry.Key.Trim();
				Regex[] compiled = Compile(entry.Value);
				_deviceTypePatterns[key] = _deviceTypePatterns.TryGetValue(key, out Regex[]? existing)
					? [.. existing, .. compiled]
					: compiled;
			}
		}
	}

	/// <summary>Normalizes configuration text.</summary>
	/// <param name="text">The configuration text; <see langword="null"/> is treated as empty.</param>
	/// <param name="deviceType">The device type key that selects platform patterns, or <see langword="null"/> to apply every family.</param>
	/// <returns>The normalized text; empty when <paramref name="text"/> has no significant lines.</returns>
	/// <remarks>
	/// The trailing whitespace trim uses <see cref="string.TrimEnd()"/> semantics (Unicode white space), matching the
	/// normalizer the workflow steps used before this type existed, so existing hashes stay stable.
	/// </remarks>
	/// <exception cref="RegexMatchTimeoutException">Thrown when an additional pattern that only the backtracking engine can
	/// run (it has a construct that engine lacks, such as a lookaround or a back reference) exceeds its match timeout; the
	/// result would otherwise be nondeterministic. A pattern the linear-time engine can run never times out in
	/// practice.</exception>
	public string Normalize(string? text, string? deviceType = null)
	{
		if (string.IsNullOrEmpty(text))
		{
			return string.Empty;
		}

		Regex[] patterns = Resolve(deviceType);
		StringBuilder builder = new(text.Length);
		int pendingBlank = 0;
		bool any = false;
		int position = 0;
		while (position <= text.Length)
		{
			int end = NextLineBreak(text, position);
			ReadOnlySpan<char> line = text.AsSpan(position, end - position).TrimEnd();
			position = end < text.Length && text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? end + 2 : end + 1;

			if (line.IsEmpty)
			{
				if (any)
				{
					pendingBlank++;
				}

				continue;
			}

			if (IsVolatile(patterns, line))
			{
				continue;
			}

			if (any)
			{
				builder.Append('\n');
				for (; pendingBlank > 0; pendingBlank--)
				{
					builder.Append('\n');
				}
			}

			pendingBlank = 0;
			builder.Append(line);
			any = true;
		}

		return builder.ToString();
	}

	/// <summary>Tests whether a single line would be dropped as volatile.</summary>
	/// <param name="line">The line, without its terminator.</param>
	/// <param name="deviceType">The device type key, or <see langword="null"/> to apply every family.</param>
	/// <returns><see langword="true"/> when a built-in or additional pattern matches the line.</returns>
	public bool IsVolatileLine(string? line, string? deviceType = null) =>
		!string.IsNullOrWhiteSpace(line) && IsVolatile(Resolve(deviceType), line.AsSpan().TrimEnd());

	private static int NextLineBreak(string text, int start)
	{
		int index = text.AsSpan(start).IndexOfAny('\r', '\n');
		return index < 0 ? text.Length : start + index;
	}

	private static Regex[] Compile(IEnumerable<string> patterns)
	{
		ArgumentNullException.ThrowIfNull(patterns);

		List<Regex> compiled = [];
		foreach (string pattern in patterns)
		{
			if (string.IsNullOrWhiteSpace(pattern))
			{
				continue;
			}

			try
			{
				compiled.Add(Engine.PatternCache.Build(pattern, RegexOptions.CultureInvariant, _matchTimeout));
			}
			catch (ArgumentException ex)
			{
				throw new ArgumentException("A normalizer pattern is not a valid regular expression.", nameof(patterns), ex);
			}
		}

		return [.. compiled];
	}

	private static (ConfigFamilyId Family, Regex Pattern)[] CompileFamilyRules(IReadOnlyList<FamilyVolatileLineRule>? rules)
	{
		if (rules is null)
		{
			return [];
		}

		List<(ConfigFamilyId Family, Regex Pattern)> compiled = [];
		foreach (FamilyVolatileLineRule rule in rules)
		{
			compiled.Add((rule.Family, Compile([rule.Pattern])[0]));
		}

		return [.. compiled];
	}

	private static bool IsVolatile(Regex[] patterns, ReadOnlySpan<char> line)
	{
		foreach (Regex pattern in patterns)
		{
			if (pattern.IsMatch(line))
			{
				return true;
			}
		}

		return false;
	}

	private Regex[] Resolve(string? deviceType)
	{
		string key = deviceType is null ? string.Empty : deviceType.Trim();
		if (_resolved.TryGetValue(key, out Regex[]? cached))
		{
			return cached;
		}

		List<Regex> patterns = [];
		ConfigFamilyId familyId = _useBuiltIn || _familyPatterns.Length > 0 ? _families.Resolve(deviceType) : ConfigFamilyId.All;
		if (_useBuiltIn)
		{
			ConfigFamily family = familyId.ToFlags();
			foreach (VolatileLinePattern builtIn in BuiltInConfigPatterns.All)
			{
				if ((builtIn.Families & family) != 0 || builtIn.Families == ConfigFamily.All)
				{
					patterns.Add(builtIn.Regex);
				}
			}
		}

		foreach ((ConfigFamilyId Family, Regex Pattern) familyPattern in _familyPatterns)
		{
			if (familyPattern.Family == familyId || familyId == ConfigFamilyId.All)
			{
				patterns.Add(familyPattern.Pattern);
			}
		}

		patterns.AddRange(_globalPatterns);
		if (key.Length > 0 && _deviceTypePatterns.TryGetValue(key, out Regex[]? specific))
		{
			patterns.AddRange(specific);
		}

		Regex[] resolved = [.. patterns];
		if (_resolved.Count < MAX_CACHED_DEVICE_TYPES)
		{
			_resolved[key] = resolved;
		}

		return resolved;
	}
}
