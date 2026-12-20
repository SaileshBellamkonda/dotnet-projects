// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

#pragma warning disable GBNP0003 // the hint belongs to the experimental endpoint model
/// <summary>
/// The hints of a platform for the protocols its devices speak besides a command line: the port and the settings that a client of such a protocol takes where a call names none.
/// </summary>
/// <remarks>
/// <para>
/// A hint is data only. The package of a protocol reads the hint of its own key from the platform of the device type of a call; a driver states it without a reference to that package.
/// </para>
/// </remarks>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
[SuppressMessage("Naming", "CA1708:Identifiers should differ by more than case", Justification = "KEY is the constant of the repository's UPPER_SNAKE_CASE rule and Key is the member that IPlatformExtension requires.")]
public sealed record EndpointHintsExtension : IPlatformExtension
{
	/// <summary>The key the extension is held under.</summary>
	public const string KEY = "endpoint-hints";

	private const int MAX_HINTS = 16;

	private const int MAX_SETTINGS = 16;

	private const int MAX_SETTING_LENGTH = 64;

	/// <inheritdoc/>
	public string Key => KEY;

	/// <summary>Gets the hints.</summary>
	/// <value>One hint per protocol, at most 16. The list is copied when it is assigned.</value>
	public required IReadOnlyList<EndpointHint> Hints { get; init => field = DescriptorChecks.Copy(value); }

	/// <inheritdoc/>
	public void Validate(string path, ICollection<PlatformViolation> violations)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(violations);

		string hints = $"{path}.{nameof(Hints)}";
		if (Hints.Count > MAX_HINTS)
		{
			DescriptorChecks.Add(violations, hints, "A platform states at most 16 endpoint hints.");
		}

		HashSet<string> protocols = new(StringComparer.Ordinal);
		for (int index = 0; index < Hints.Count; index++)
		{
			string at = $"{hints}[{index}]";
			if (Hints[index] is not { } hint)
			{
				DescriptorChecks.Add(violations, at, "An endpoint hint is missing.");
				continue;
			}

			if (!ProtocolKeys.IsValid(hint.Protocol))
			{
				DescriptorChecks.Add(violations, $"{at}.{nameof(EndpointHint.Protocol)}", "A protocol is 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter.");
			}
			else if (!protocols.Add(hint.Protocol))
			{
				DescriptorChecks.Add(violations, $"{at}.{nameof(EndpointHint.Protocol)}", "A protocol has one hint.");
			}

			if (hint.Port is < 1 or > 65535)
			{
				DescriptorChecks.Add(violations, $"{at}.{nameof(EndpointHint.Port)}", "A port is 1 to 65535.");
			}

			if (hint.Settings.Count > MAX_SETTINGS
				|| hint.Settings.Any(static setting => string.IsNullOrWhiteSpace(setting.Key) || setting.Key.Length > MAX_SETTING_LENGTH || setting.Value is null || setting.Value.Length > MAX_SETTING_LENGTH))
			{
				DescriptorChecks.Add(violations, $"{at}.{nameof(EndpointHint.Settings)}", "A hint has at most 16 settings, each with a name of 1 to 64 characters and a value of at most 64.");
			}
		}
	}

	/// <summary>Determines whether another extension holds the same hints in the same order.</summary>
	/// <param name="other">The other extension.</param>
	/// <returns><see langword="true"/> when the hints are equal one by one.</returns>
	public bool Equals(EndpointHintsExtension? other) => ReferenceEquals(this, other) || (other is not null && Hints.SequenceEqual(other.Hints));

	/// <inheritdoc/>
	public override int GetHashCode() => Hints.Aggregate(Hints.Count, static (hash, hint) => HashCode.Combine(hash, hint));
}
#pragma warning restore GBNP0003
