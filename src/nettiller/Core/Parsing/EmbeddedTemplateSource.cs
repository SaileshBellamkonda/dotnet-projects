// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// An <see cref="ITemplateSource"/> over the resources that an assembly embeds below a prefix: the way a package hands the template files it embeds to an engine.
/// </summary>
/// <remarks>
/// <para>
/// This type is the one reader of manifest resources in the NetTiller libraries that the reflection scan covers; the
/// template-parsing projects, which the scan leaves out, read their own resources. A package passes its own assembly
/// (for example <c>typeof(SomeType).Assembly</c>) and the prefix of the resource names that its project file gives
/// the embedded files, and calls no resource API itself. The names of the source are the resource names without the prefix, so a file embedded as <c>templates/show/version.template</c> under the prefix <c>templates/</c> is named
/// <c>show/version.template</c>. The prefix is matched exactly, with case, and a resource whose name is the prefix alone is not listed.
/// </para>
/// <para>
/// The names are read once, when the source is made, and never change afterwards, so the source is safe for concurrent calls and a name that is not in the list is never looked up in the assembly. Nothing is found by reflection: the calls read data that the
/// assembly embeds, carry no annotation for trimming or native AOT, and keep working in a trimmed or native build because the resources stay in the assembly.
/// </para>
/// </remarks>
public sealed class EmbeddedTemplateSource : ITemplateSource
{
	private const string NOT_FOUND_MESSAGE = "The template source holds no resource of that name.";

	private readonly Assembly _assembly;
	private readonly string _resourcePrefix;
	private readonly FrozenSet<string> _nameSet;

	/// <summary>
	/// Initializes a new instance of the <see cref="EmbeddedTemplateSource"/> class.
	/// </summary>
	/// <param name="assembly">The assembly that embeds the resources.</param>
	/// <param name="resourcePrefix">The start of the names of the resources to list, matched exactly: not empty and not blank, because an empty prefix would list every resource of the assembly.</param>
	/// <exception cref="ArgumentNullException"><paramref name="assembly"/> or <paramref name="resourcePrefix"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="resourcePrefix"/> is empty or blank.</exception>
	public EmbeddedTemplateSource(Assembly assembly, string resourcePrefix)
	{
		ArgumentNullException.ThrowIfNull(assembly);
		ArgumentException.ThrowIfNullOrWhiteSpace(resourcePrefix);

		_assembly = assembly;
		_resourcePrefix = resourcePrefix;

		string[] names =
		[
			.. assembly.GetManifestResourceNames()
				.Where(resource => resource.Length > resourcePrefix.Length && resource.StartsWith(resourcePrefix, StringComparison.Ordinal))
				.Select(resource => resource[resourcePrefix.Length..]),
		];
		Array.Sort(names, StringComparer.Ordinal);

		Names = Array.AsReadOnly(names);
		_nameSet = names.ToFrozenSet(StringComparer.Ordinal);
	}

	/// <inheritdoc/>
	public IReadOnlyCollection<string> Names { get; }

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="FileNotFoundException"><paramref name="name"/> is not one of <see cref="Names"/>, or the assembly gives no stream for it. The text is fixed and does not repeat the name.</exception>
	public Stream Open(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		return _nameSet.Contains(name)
			? _assembly.GetManifestResourceStream(_resourcePrefix + name) ?? throw new FileNotFoundException(NOT_FOUND_MESSAGE)
			: throw new FileNotFoundException(NOT_FOUND_MESSAGE);
	}
}
