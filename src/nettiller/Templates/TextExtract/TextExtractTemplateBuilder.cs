// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// The <see cref="ITemplatesBuilder"/> that <c>UseTextExtractTemplates</c> hands to its templates callback: it reads the one content format of TextExtract and holds the packs that the host adds and removes.
/// </summary>
/// <remarks>
/// <para>
/// Every call of the four operations is recorded in <see cref="Operations"/>, in call order, with its arguments, and has its effect at once, against what the earlier calls left. <see cref="AddPack"/> holds the pack, and a pack whose id is held
/// already takes the place of the held one and keeps its position, so the same pack added twice is held once. <see cref="RemovePack"/> takes the held pack out, with the changes of its templates; a pack that is not held changes nothing and is
/// reported as information.
/// </para>
/// <para>
/// <see cref="UpdateTemplate"/> and <see cref="RemoveTemplate"/> change the templates of the packs that are held when the call is made, and of those packs only: the directory and the providers are not the engine's
/// content (see <see cref="PackChanges"/>). A pack holds a template for a platform when it can be read, declares the platform (compared ignoring case) and its source lists the file of that name, and the template has not been removed since. An
/// update of a template that no held pack holds is a problem, because a call that the host made must not do nothing without saying so; so is an update whose content has errors, and the content is then not applied. A removal of a template that
/// no held pack holds is information. The last change of a template decides: two updates leave the second, an update and then a removal leave the removal, and an update after a removal is an update of a template that is not there. A change is by
/// the name of the template and is kept by the pack, so it stays when the pack is added again under the same id and goes with the pack when it is removed.
/// </para>
/// <para>
/// What follows from the rules, written down so that it is not a surprise. Removing one template hides the whole catalog row that lists it, and the rows after it in the catalog of that pack are not tried for that platform and command (a row
/// that lists several templates is not served in part). An update is parsed alone and not as a member of the template set of its row, so a rejection of the whole set shows at the lookup and
/// not at the start. The change is by the name of the template and not by the platform, so two platforms of one pack share a change, as they share the template in the real catalogs. <see cref="RemovePack"/> drops the changes and <see cref="AddPack"/>
/// of the same id keeps them: a removal and then an addition loses them, two additions keep them, and a pack that is added again with a source that lacks the updated name leaves the update without effect and writes no finding. A pack added after
/// an update does not receive it, because the update was made against the packs held at that moment (a lookup by name is the exception, below). A template that only a directory or a provider holds is not changed by these calls.
/// </para>
/// <para>
/// A lookup by name has no platform, so the packs that read one source answer it alike (<see cref="ChangesByName"/>): of the changes of a name that the held packs of the source have, the one of the latest call decides, also for a pack of
/// that source that has no change of its own, a pack added after the call included. The sources are told apart by their instance. A lookup by platform and command sees the changes of its own pack and no other.
/// </para>
/// <para>
/// The findings are written to the feature log on the template-engine seam, under the owner of this package, with the key of the pack or of the template (the platform, a dot and the name), and with fixed text: the content of an update, and
/// the diagnostics of a content that has errors, which can echo it, are never in a finding. A key follows the name grammar: characters outside it become underscores and the key is cut to the longest length, so a pack id or a template name that
/// the interface accepts can never make the record helper refuse the finding. The findings are held back until <see cref="Flush"/>, which the verb calls once the engine is registered, so that a call that is refused leaves nothing in the log.
/// </para>
/// </remarks>
/// <param name="services">The service collection that the findings are written to.</param>
/// <param name="name">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
internal sealed class TextExtractTemplateBuilder(IServiceCollection services, string? name) : ITemplatesBuilder
{
	/// <summary>The id of the content format that TextExtract reads: the keyword that opens a template, and the key of the engine on the template-engine seam.</summary>
	internal const string FORMAT = "textextract";

	/// <summary>The finding of the removal of a pack that is not held.</summary>
	internal const string NOTHING_TO_REMOVE = "There was no pack with this id to remove, so this call changed nothing.";

	/// <summary>The finding of an update of a template that no held pack holds.</summary>
	internal const string UPDATE_OF_ABSENT = "There was no template of this name for this platform in a template pack, so this call changed nothing.";

	/// <summary>The finding of an update whose content has errors.</summary>
	internal const string UPDATE_UNREADABLE = "The new content of the template has errors, so this call changed nothing.";

	/// <summary>The finding of the removal of a template that no held pack holds.</summary>
	internal const string REMOVE_OF_ABSENT = "No pack holds this template, so nothing changed; templates of a directory or a provider are not removed by this call.";

	private const int MAX_KEY_LENGTH = 64;

	private const int FINGERPRINT_LENGTH = 8;

	private static readonly string[] _readableFormats = [FORMAT];

	private readonly List<TemplatePack> _packs = [];

	// By the id of the pack: the last change of a template, by the name of the template.
	private readonly Dictionary<string, Dictionary<string, Change>> _changes = new(StringComparer.Ordinal);

	private readonly List<TemplateOperation> _operations = [];

	private readonly List<(string Key, FeatureSeverity Severity, string Text)> _findings = [];

	/// <inheritdoc/>
	public IServiceCollection Services { get; } = services;

	/// <inheritdoc/>
	public string? Name { get; } = name;

	/// <inheritdoc/>
	public IReadOnlyCollection<string> ReadableFormats => _readableFormats;

	/// <summary>Gets the packs that are held, in the order they were added.</summary>
	/// <value>The packs after the operations of the host were applied; a view that follows later operations.</value>
	internal IReadOnlyList<TemplatePack> Packs => _packs;

	/// <summary>Gets the single-template changes that the calls left, for the packs that are held.</summary>
	/// <value>A snapshot by the id of the pack, with an entry for each pack that has a change; it does not follow later operations.</value>
	internal IReadOnlyDictionary<string, PackChanges> Changes => _changes.ToDictionary(static held => held.Key, static held => ContentsOf(held.Value), StringComparer.Ordinal);

	/// <summary>Gets what the single-template calls left for a lookup by name, by the source that the held packs read.</summary>
	/// <value>
	/// A snapshot with an entry for each source instance of a held pack that has a change: for each name, the change of the latest call among the held packs of that source. It does not follow later operations. A pack that was removed took its
	/// changes with it, and a pack that the engine cannot read gives none.
	/// </value>
	internal IReadOnlyDictionary<ITemplateSource, PackChanges> ChangesByName
	{
		get
		{
			Dictionary<ITemplateSource, Dictionary<string, Change>> latest = new(ReferenceEqualityComparer.Instance);
			foreach (TemplatePack pack in _packs)
			{
				// A pack that was added again may have no source to read: it gives nothing here, and the registration refuses it with an exception that names what is missing.
				if (!_changes.TryGetValue(pack.Id, out Dictionary<string, Change>? changes) || PackTemplateProvider.ReadableVariant(pack)?.Source is not { } source)
				{
					continue;
				}

				if (!latest.TryGetValue(source, out Dictionary<string, Change>? merged))
				{
					merged = new Dictionary<string, Change>(StringComparer.Ordinal);
					latest.Add(source, merged);
				}

				foreach ((string name, Change change) in changes)
				{
					if (!merged.TryGetValue(name, out Change held) || held.Call < change.Call)
					{
						merged[name] = change;
					}
				}
			}

			return latest.ToDictionary(static held => held.Key, static held => ContentsOf(held.Value), (IEqualityComparer<ITemplateSource>)ReferenceEqualityComparer.Instance);
		}
	}

	/// <summary>Gets every call of the four operations, in call order.</summary>
	/// <value>A view that follows later operations.</value>
	internal IReadOnlyList<TemplateOperation> Operations => _operations;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="pack"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name.</exception>
	public ITemplatesBuilder AddPack(string owner, TemplatePack pack)
	{
		FeatureNames.Require(owner, nameof(owner));
		ArgumentNullException.ThrowIfNull(pack);

		_operations.Add(new TemplateOperation(TemplateOperationKind.AddPack, owner, pack, null, null, null, null));
		int held = _packs.FindIndex(existing => string.Equals(existing.Id, pack.Id, StringComparison.Ordinal));
		if (held >= 0)
		{
			_packs[held] = pack;
		}
		else
		{
			_packs.Add(pack);
		}

		return this;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="packId"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, or <paramref name="packId"/> is blank.</exception>
	public ITemplatesBuilder RemovePack(string owner, string packId)
	{
		FeatureNames.Require(owner, nameof(owner));
		ArgumentException.ThrowIfNullOrWhiteSpace(packId);

		_operations.Add(new TemplateOperation(TemplateOperationKind.RemovePack, owner, null, packId, null, null, null));
		if (_packs.RemoveAll(existing => string.Equals(existing.Id, packId, StringComparison.Ordinal)) == 0)
		{
			_findings.Add((KeyOf(packId), FeatureSeverity.Information, NOTHING_TO_REMOVE));
		}

		_ = _changes.Remove(packId);

		return this;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/>, <paramref name="platform"/>, <paramref name="templateName"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, or <paramref name="platform"/> or <paramref name="templateName"/> is blank.</exception>
	public ITemplatesBuilder UpdateTemplate(string owner, string platform, string templateName, string content)
	{
		FeatureNames.Require(owner, nameof(owner));
		ArgumentException.ThrowIfNullOrWhiteSpace(platform);
		ArgumentException.ThrowIfNullOrWhiteSpace(templateName);
		ArgumentNullException.ThrowIfNull(content);

		_operations.Add(new TemplateOperation(TemplateOperationKind.UpdateTemplate, owner, null, null, platform, templateName, content));
		TemplatePack[] holders = Holders(platform, templateName);
		if (holders.Length == 0)
		{
			_findings.Add((TemplateKeyOf(platform, templateName), FeatureSeverity.Problem, UPDATE_OF_ABSENT));
			return this;
		}

		// The options of the host change the match timeout only, which a template of the same text does not depend on, so the default options decide whether the content has errors.
		if (!TextExtractTemplate.Parse(content, TemplateOptions.Default).Succeeded)
		{
			_findings.Add((TemplateKeyOf(platform, templateName), FeatureSeverity.Problem, UPDATE_UNREADABLE));
			return this;
		}

		foreach (TemplatePack holder in holders)
		{
			ChangesOf(holder)[templateName] = new Change(content, _operations.Count);
		}

		return this;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/>, <paramref name="platform"/> or <paramref name="templateName"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, or <paramref name="platform"/> or <paramref name="templateName"/> is blank.</exception>
	public ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName)
	{
		FeatureNames.Require(owner, nameof(owner));
		ArgumentException.ThrowIfNullOrWhiteSpace(platform);
		ArgumentException.ThrowIfNullOrWhiteSpace(templateName);

		_operations.Add(new TemplateOperation(TemplateOperationKind.RemoveTemplate, owner, null, null, platform, templateName, null));
		TemplatePack[] holders = Holders(platform, templateName);
		if (holders.Length == 0)
		{
			_findings.Add((TemplateKeyOf(platform, templateName), FeatureSeverity.Information, REMOVE_OF_ABSENT));
			return this;
		}

		foreach (TemplatePack holder in holders)
		{
			ChangesOf(holder)[templateName] = new Change(null, _operations.Count);
		}

		return this;
	}

	/// <summary>Writes the findings that the operations held back, in call order, to the feature log, and forgets them.</summary>
	/// <remarks>The verb calls this once the engine is registered: a call that is refused before that leaves nothing in the log.</remarks>
	internal void Flush()
	{
		(string Key, FeatureSeverity Severity, string Text)[] pending = [.. _findings];
		_findings.Clear();

		foreach ((string key, FeatureSeverity severity, string text) in pending)
		{
			_ = this.RecordFinding(FeatureSeams.TEMPLATE_ENGINE, key, severity, text, NetTillerTextExtractBuilderExtensions.OWNER);
		}
	}

	// The held packs that hold a template for a platform: the pack is readable, declares the platform, lists the file of the template in its source, and the template was not removed. Only the packs that declare the platform are asked for the names
	// of their source, and only here, so a pack that no call touches is never read. A source that cannot list its names holds nothing.
	private TemplatePack[] Holders(string platform, string templateName) =>
		[.. _packs.Where(pack => PackTemplateProvider.CanRead(pack) && Declares(pack, platform) && !IsRemoved(pack, templateName) && Lists(pack, templateName))];

	private static bool Declares(TemplatePack pack, string platform) => pack.Platforms.Contains(platform, StringComparer.OrdinalIgnoreCase);

	private bool IsRemoved(TemplatePack pack, string templateName) => _changes.TryGetValue(pack.Id, out Dictionary<string, Change>? changes) && changes.TryGetValue(templateName, out Change change) && change.Content is null;

	private static PackChanges ContentsOf(Dictionary<string, Change> changes) => new(changes.ToDictionary(static change => change.Key, static change => change.Value.Content, StringComparer.Ordinal));

	private static bool Lists(TemplatePack pack, string templateName)
	{
		try
		{
			return PackTemplateProvider.ReadableVariant(pack)!.Source.Names.Contains(templateName + TemplateFileNames.TEMPLATE_EXTENSION, StringComparer.Ordinal);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
		{
			return false;
		}
	}

	private Dictionary<string, Change> ChangesOf(TemplatePack pack)
	{
		if (!_changes.TryGetValue(pack.Id, out Dictionary<string, Change>? changes))
		{
			changes = new Dictionary<string, Change>(StringComparer.Ordinal);
			_changes.Add(pack.Id, changes);
		}

		return changes;
	}

	/// <summary>Holds a text to the name grammar: a character outside it becomes an underscore, and the text is cut to the longest length, from the start.</summary>
	/// <param name="text">The text, for example a pack id or the name of a credential domain.</param>
	/// <returns>A key that the record helper accepts.</returns>
	internal static string KeyOf(string text) =>
		string.Concat(text.Take(MAX_KEY_LENGTH).Select(static character => FeatureNames.IsValidName(character.ToString()) ? character : '_'));

	/// <summary>Makes the key of the finding about a template: the platform, a dot and the name, held to the name grammar. A text of at most 64 characters is held to the grammar only (a character outside it becomes an underscore); a longer text (35 of the 549 bundled templates give one) is cut to 55 characters and ends in a hyphen and a fingerprint of the whole text.</summary>
	/// <param name="platform">The platform of the call.</param>
	/// <param name="templateName">The name of the template.</param>
	/// <returns>A key that the record helper accepts. A key that ends in a fingerprint belongs to one text: two different long texts that share their first 55 characters keep two keys. A key of a short text can be shared with another short text that differs from it only in characters outside the grammar; no platform and template name of the bundle has such a character, so no two bundled templates share a key.</returns>
	internal static string TemplateKeyOf(string platform, string templateName)
	{
		string text = platform + "." + templateName;
		return text.Length <= MAX_KEY_LENGTH
			? KeyOf(text)
			: KeyOf(text[..(MAX_KEY_LENGTH - FINGERPRINT_LENGTH - 1)]) + "-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..FINGERPRINT_LENGTH];
	}

	// The content that replaced a template, or null for a template that was removed, and the number of the call that did it, which puts the changes of different packs in the order the host made them.
	private readonly record struct Change(string? Content, int Call);
}
