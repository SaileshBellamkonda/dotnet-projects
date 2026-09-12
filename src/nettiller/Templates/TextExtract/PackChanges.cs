// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// The single-template changes that the host made: a template whose content was replaced, and a template that was removed, each by the name of the template.
/// </summary>
/// <remarks>
/// <para>
/// The changes are what the engine keeps of <see cref="ITemplatesBuilder.UpdateTemplate"/> and <see cref="ITemplatesBuilder.RemoveTemplate"/> for a pack: the last change of a name decides, a name that was updated and then removed is
/// removed, and a removal is a tombstone (a name with no content) that the pack provider honours. The content is an opaque text that only the provider of the pack reads, as it reads the file it replaces; it is never written to a
/// finding, a log line or a message. A change names a template, not a platform: the platform of the call only picks the packs that hold the template. An instance holds either the changes of one pack, which a lookup by platform and command
/// sees, or what the packs over one source have between them, which a lookup by name sees.
/// </para>
/// <para>
/// An instance is a snapshot and is never changed after it was made, so a provider and the sources that hand it over can share it between threads.
/// </para>
/// </remarks>
internal sealed class PackChanges
{
	private readonly Dictionary<string, string?> _changes;

	/// <summary>Initializes a new instance of the <see cref="PackChanges"/> class.</summary>
	/// <param name="changes">The changes by the name of the template: the new content, or <see langword="null"/> for a template that was removed; the entries are copied.</param>
	/// <exception cref="ArgumentNullException"><paramref name="changes"/> is <see langword="null"/>.</exception>
	internal PackChanges(IReadOnlyDictionary<string, string?> changes)
	{
		ArgumentNullException.ThrowIfNull(changes);

		_changes = new Dictionary<string, string?>(changes, StringComparer.Ordinal);
		HasRemovals = _changes.Values.Any(static content => content is null);
	}

	/// <summary>Gets the changes of a pack that the host did not touch.</summary>
	/// <value>An instance that holds no change.</value>
	internal static PackChanges None { get; } = new(new Dictionary<string, string?>());

	/// <summary>Gets a value indicating whether some template was removed.</summary>
	/// <value><see langword="true"/> when at least one name is removed, which is what makes a lookup by platform and command check the matched entry.</value>
	internal bool HasRemovals { get; }

	/// <summary>Determines whether a template was removed.</summary>
	/// <param name="name">The name of the template.</param>
	/// <returns><see langword="true"/> when the last change of <paramref name="name"/> is a removal.</returns>
	internal bool IsRemoved(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		return _changes.TryGetValue(name, out string? content) && content is null;
	}

	/// <summary>Determines whether the content of a template was replaced, and gets the new content.</summary>
	/// <param name="name">The name of the template.</param>
	/// <param name="content">The new content when the last change of <paramref name="name"/> is an update.</param>
	/// <returns><see langword="true"/> when the last change of <paramref name="name"/> is an update.</returns>
	internal bool TryGetContent(string name, [NotNullWhen(true)] out string? content)
	{
		ArgumentNullException.ThrowIfNull(name);

		return _changes.TryGetValue(name, out content) && content is not null;
	}

	/// <summary>Determines whether any of some template names was removed.</summary>
	/// <param name="names">The names of the templates that an entry of a catalog lists.</param>
	/// <returns><see langword="true"/> when at least one of <paramref name="names"/> is removed.</returns>
	internal bool RemovesAny(IEnumerable<string> names)
	{
		ArgumentNullException.ThrowIfNull(names);

		return HasRemovals && names.Any(IsRemoved);
	}
}
