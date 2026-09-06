// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The extensions and detection signatures that a registry attaches to the platforms of its drivers, applied when a descriptor is read.
/// </summary>
/// <remarks>
/// <para>
/// The overlay is applied at read time and stores nothing in the registrations. A registration, and the holder of its descriptor, is shared by every registry copied from the registry that created it, including
/// <see cref="DeviceDriverRegistry.Default"/>; merging an attachment into that holder would show it in registries that never asked for it, and a registry copied before the attachment was made would keep an
/// older answer. So a merged descriptor is kept in a table that belongs to this overlay and is keyed by the descriptor of the registration, and the descriptor itself is never changed.
/// </para>
/// <para>
/// Per platform and key the choice is: the last attachment; an attachment beats the entry the descriptor holds, and an attachment without an extension removes the entry the descriptor holds. The signatures are added to
/// the ones the descriptor holds. Which platform an attachment reaches is decided by the name and the
/// aliases of the descriptor (<see cref="PlatformExtensionAttachment.Reaches"/>), so every key of a platform answers the same extensions, whichever registration created its descriptor. The merged copy is
/// kept for each descriptor object, not for each platform: registrations that create descriptors of their own get a copy of their own.
/// </para>
/// </remarks>
internal sealed class PlatformExtensionOverlay
{
	private readonly ConditionalWeakTable<PlatformDescriptor, PlatformDescriptor> _merged = new();

	private readonly ConditionalWeakTable<PlatformDescriptor, PlatformDescriptor>.CreateValueCallback _merge;

	/// <summary>Initializes a new instance of the <see cref="PlatformExtensionOverlay"/> class.</summary>
	/// <param name="attachments">The attachments in the order they were made; the list is not changed afterwards.</param>
	/// <param name="signatures">The detection signatures in the order they were attached; the list is not changed afterwards.</param>
	internal PlatformExtensionOverlay(IReadOnlyList<PlatformExtensionAttachment> attachments, IReadOnlyList<PlatformSignatureAttachment> signatures)
	{
		Attachments = attachments;
		Signatures = signatures;
		_merge = Merge;
	}

	/// <summary>Gets the attachments in the order they were made.</summary>
	internal IReadOnlyList<PlatformExtensionAttachment> Attachments { get; }

	/// <summary>Gets the detection signatures in the order they were attached.</summary>
	internal IReadOnlyList<PlatformSignatureAttachment> Signatures { get; }

	/// <summary>Gets the descriptor of a platform with the attachments that reach it.</summary>
	/// <param name="descriptor">The descriptor of a registration.</param>
	/// <returns><paramref name="descriptor"/> itself when no attachment reaches it; otherwise a copy that holds the attached extensions and signatures, the same copy for every call with the same descriptor object.</returns>
	/// <remarks>Threads that read a descriptor for the first time at once may each merge it; one result is published and every caller gets it.</remarks>
	internal PlatformDescriptor Apply(PlatformDescriptor descriptor) => _merged.GetValue(descriptor, _merge);

	/// <summary>Finds the problems of the attachments against the platforms the registry holds.</summary>
	/// <param name="find">Gets the descriptor of the driver registered under a platform, or <see langword="null"/> when none is.</param>
	/// <returns>
	/// A fixed message per problem, without repeats: a platform no driver is registered under, a key whose driver describes another platform, and a key of a platform with two different values attached. The
	/// messages quote the platform and the key, which follow their grammars, and never a value.
	/// </returns>
	internal IReadOnlyList<string> Verify(Func<string, PlatformDescriptor?> find)
	{
		List<string> problems = [];
		HashSet<string> seen = new(StringComparer.Ordinal);
		List<(string Name, PlatformExtensionAttachment Attachment)> reached = [];

		void Report(string message)
		{
			if (seen.Add(message))
			{
				problems.Add(message);
			}
		}

		foreach (PlatformExtensionAttachment attachment in Attachments)
		{
			if (find(attachment.Platform) is not { } descriptor)
			{
				Report($"The extension '{attachment.Key}' is attached to the platform '{attachment.Platform}', which no driver of the registry is registered under.");
			}
			else if (!attachment.Reaches(descriptor))
			{
				Report(
					$"The extension '{attachment.Key}' is attached to the platform '{attachment.Platform}', but the driver registered under that key describes the platform '{descriptor.Name}'. Attach it to '{descriptor.Name}'.");
			}
			else if (attachment.Extension is not null)
			{
				reached.Add((descriptor.Name, attachment));
			}
		}

		foreach (IGrouping<(string Name, string Key), PlatformExtensionAttachment> group in reached.GroupBy(static pair => (pair.Name, pair.Attachment.Key), static pair => pair.Attachment))
		{
			List<PlatformExtensionAttachment> attachments = [.. group];
			if (!AllAlike(attachments))
			{
				Report($"Two different values are attached to the extension '{group.Key.Key}' of the platform '{group.Key.Name}'. Attach one of them, or use UpdatePlatformExtension to choose.");
			}
		}

		return problems;
	}

	private static bool AllAlike(List<PlatformExtensionAttachment> attachments)
	{
		IPlatformExtension? first = attachments[0].Extension;
		return attachments.TrueForAll(attachment => ReferenceEquals(first, attachment.Extension) || (first is not null && first.Equals(attachment.Extension)));
	}

	private PlatformDescriptor Merge(PlatformDescriptor descriptor)
	{
		List<PlatformExtensionAttachment> applicable = [.. Attachments.Where(attachment => attachment.Reaches(descriptor))];
		List<DetectionSignature> signatures = [.. Signatures.Where(signature => signature.Reaches(descriptor)).Select(static signature => signature.Signature)];
		if (applicable.Count == 0 && signatures.Count == 0)
		{
			return descriptor;
		}

		PlatformDescriptor merged = descriptor;
		if (applicable.Count > 0)
		{
			Dictionary<string, IPlatformExtension> extensions = new(descriptor.Extensions, StringComparer.Ordinal);
			foreach (IGrouping<string, PlatformExtensionAttachment> group in applicable.GroupBy(static attachment => attachment.Key, StringComparer.Ordinal))
			{
				if (group.Last().Extension is { } extension)
				{
					extensions[group.Key] = extension;
				}
				else
				{
					_ = extensions.Remove(group.Key);
				}
			}

			merged = merged with { Extensions = extensions };
		}

		return signatures.Count == 0 ? merged : merged with { Detection = [.. merged.Detection, .. signatures] };
	}
}
