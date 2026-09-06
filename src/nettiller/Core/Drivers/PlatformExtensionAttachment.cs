// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// An extension that a registry builder attaches to a platform: which platform, which extension, and under which key, or the removal of the entry that the description of the platform holds under a key.
/// </summary>
/// <param name="Platform">The platform it is attached to, in the form <see cref="Create"/> normalizes it to: lower case.</param>
/// <param name="Key">The key of the extension, read once when the extension was attached.</param>
/// <param name="Extension">The extension, or <see langword="null"/> when the attachment removes the entry that the description of the platform holds under <paramref name="Key"/>.</param>
/// <remarks>
/// The checks are made when the attachment is created, so that a mistake fails in the call that made it. The key is kept as it was then: an extension is immutable, and a registry must not answer another key than
/// the one it verified. An attachment beats the entry that the description holds under the same key.
/// </remarks>
internal sealed record PlatformExtensionAttachment(string Platform, string Key, IPlatformExtension? Extension)
{
	/// <summary>Checks the arguments of an attachment and creates it.</summary>
	/// <param name="platform">The platform: its name or one of its aliases; the letter case and the white space around it do not matter.</param>
	/// <param name="extension">The extension.</param>
	/// <returns>The attachment.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/> or <paramref name="extension"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="platform"/> is blank or not a platform name, the key of <paramref name="extension"/> does not follow the grammar of a key, or <paramref name="extension"/> does not validate. The messages are fixed text and
	/// never quote the platform. The key is quoted only inside the <c>Extensions[key]</c> path of the message of an extension that does not validate, which lists every violation by path, and only after the key has passed
	/// the grammar of a key.
	/// </exception>
	internal static PlatformExtensionAttachment Create(string platform, IPlatformExtension extension)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(platform);
		ArgumentNullException.ThrowIfNull(extension);

		string target = NormalizePlatform(platform);

		string key = extension.Key;
		if (!DescriptorChecks.IsExtensionKey(key))
		{
			throw new ArgumentException(DescriptorChecks.EXTENSION_KEY_MESSAGE, nameof(extension));
		}

		List<PlatformViolation> violations = [];
		extension.Validate($"Extensions[{key}]", violations);
		if (violations.Count > 0)
		{
			throw new ArgumentException(
				"The extension is not valid: " + string.Join(' ', violations.Select(static violation => $"{violation.Path}: {violation.Message}")),
				nameof(extension));
		}

		return new PlatformExtensionAttachment(target, key, extension);
	}

	/// <summary>Checks the arguments of the removal of an entry and creates it.</summary>
	/// <param name="platform">The platform: its name or one of its aliases; the letter case and the white space around it do not matter.</param>
	/// <param name="extensionKey">The key of the entry to remove.</param>
	/// <returns>The attachment that removes the entry.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/> or <paramref name="extensionKey"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="platform"/> is blank or not a platform name, or <paramref name="extensionKey"/> does not follow the grammar of a key. The messages are fixed text and never quote the platform or the key.</exception>
	internal static PlatformExtensionAttachment CreateRemoval(string platform, string extensionKey)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(platform);
		ArgumentNullException.ThrowIfNull(extensionKey);

		string target = NormalizePlatform(platform);
		if (!DescriptorChecks.IsExtensionKey(extensionKey))
		{
			throw new ArgumentException(DescriptorChecks.EXTENSION_KEY_MESSAGE, nameof(extensionKey));
		}

		return new PlatformExtensionAttachment(target, extensionKey, null);
	}

	/// <summary>Normalizes the name of a platform the way an attachment holds it.</summary>
	/// <param name="platform">The platform: its name or one of its aliases; the letter case and the white space around it do not matter.</param>
	/// <returns>The name, trimmed, in lower case.</returns>
	/// <exception cref="ArgumentException"><paramref name="platform"/> is not a platform name; the message is fixed text and never quotes the platform.</exception>
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The text is lower-cased to meet the lower-case grammar of a platform name, which is how the descriptors spell it; it is not compared in upper case anywhere.")]
	internal static string NormalizePlatform(string platform)
	{
		string target = platform.Trim().ToLowerInvariant();
		if (!PlatformDescriptor.IsPlatformName(target))
		{
			throw new ArgumentException("A platform is lower case: letters, digits, and underscores, starting with a letter.", nameof(platform));
		}

		return target;
	}

	/// <summary>Determines whether the attachment reaches a platform.</summary>
	/// <param name="descriptor">The description of the platform.</param>
	/// <returns><see langword="true"/> when the platform of the attachment is the name of <paramref name="descriptor"/> or one of its aliases, compared without regard to case.</returns>
	internal bool Reaches(PlatformDescriptor descriptor) =>
		string.Equals(descriptor.Name, Platform, StringComparison.OrdinalIgnoreCase) || descriptor.Aliases.Contains(Platform, StringComparer.OrdinalIgnoreCase);
}
