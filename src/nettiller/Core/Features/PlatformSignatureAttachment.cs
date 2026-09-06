// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// A detection signature that a registry attaches to a platform, in addition to the signatures its description holds.
/// </summary>
/// <param name="Platform">The platform it is attached to: the name of its driver, or an alias of it.</param>
/// <param name="Signature">The signature, which has been validated.</param>
/// <remarks>
/// The overlay of the registry applies the attachment when a description is read, as it applies the attached extensions, so the description of the driver is not changed and neither is another registry that shares it.
/// </remarks>
internal sealed record PlatformSignatureAttachment(string Platform, DetectionSignature Signature)
{
	/// <summary>Determines whether the attachment reaches a platform.</summary>
	/// <param name="descriptor">The description of the platform.</param>
	/// <returns><see langword="true"/> when the platform of the attachment is the name of <paramref name="descriptor"/> or one of its aliases, compared without regard to case.</returns>
	internal bool Reaches(PlatformDescriptor descriptor)
	{
		ArgumentNullException.ThrowIfNull(descriptor);

		return string.Equals(descriptor.Name, Platform, StringComparison.OrdinalIgnoreCase) || descriptor.Aliases.Contains(Platform, StringComparer.OrdinalIgnoreCase);
	}
}
